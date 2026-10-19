using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Users;

public sealed record RegisterUserCommand(
    Guid? ActorId, string Email, string DisplayName, string Role, string Password) : ICommand<Guid>;

/// <summary>
/// Registration is open exactly once: while no account exists, so the instance can be
/// bootstrapped. From then on it is an owner-only action — this is a single-tenant deployment
/// of a multi-tenant model, and a public sign-up form would hand the site to a stranger.
/// </summary>
public sealed class RegisterUserHandler : ICommandHandler<RegisterUserCommand, Guid>
{
    private readonly IUserRepository _users;
    private readonly IPasswordHasher _hasher;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public RegisterUserHandler(
        IUserRepository users, IPasswordHasher hasher, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _hasher = hasher;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<Guid>> Handle(RegisterUserCommand c, CancellationToken ct)
    {
        var isFirstAccount = !await _users.Any(ct);

        if (!isFirstAccount)
        {
            var actor = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
            if (actor.IsFailure) return Result<Guid>.Fail(actor.Error);
        }

        var email = EmailAddress.Create(c.Email);
        if (email.IsFailure) return Result<Guid>.Fail(email.Error);

        if (await _users.EmailExists(email.Value.Value, ct))
            return Result<Guid>.Fail(ApplicationErrors.EmailTaken);

        var role = Mapping.ToEnum<UserRole>(c.Role, "user.role");
        if (role.IsFailure) return Result<Guid>.Fail(role.Error);

        // Whatever the first request asks for, it becomes the administrator: an instance with no
        // administrator can never create one, because creating accounts requires being one.
        var effectiveRole = isFirstAccount ? UserRole.Administrator : role.Value;

        if (string.IsNullOrWhiteSpace(c.Password) || c.Password.Length < Auth.SetPasswordHandler.MinimumLength)
            return Result<Guid>.Fail(new Error("user.password_weak",
                $"A password must be at least {Auth.SetPasswordHandler.MinimumLength} characters."));

        var user = User.Register(email.Value, c.DisplayName, effectiveRole, _clock);
        if (user.IsFailure) return Result<Guid>.Fail(user.Error);

        // An account without a credential could never sign in, so registration always sets one.
        var hash = Domain.Users.PasswordHash.FromHashed(_hasher.Hash(c.Password));
        if (hash.IsFailure) return Result<Guid>.Fail(hash.Error);

        var applied = user.Value.SetPassword(hash.Value, _clock);
        if (applied.IsFailure) return Result<Guid>.Fail(applied.Error);

        _users.Add(user.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(user.Value.Id.Value);
    }
}

public sealed record UpdateUserCommand(Guid ActorId, Guid UserId, string DisplayName, string Role) : ICommand<bool>;
public sealed record SuspendUserCommand(Guid ActorId, Guid UserId, string? Reason) : ICommand<bool>;
public sealed record ReactivateUserCommand(Guid ActorId, Guid UserId) : ICommand<bool>;
public sealed record DeleteUserCommand(Guid ActorId, Guid UserId) : ICommand<bool>;

/// <summary>Load the target account, but only after proving the caller is an active owner.</summary>
public abstract class UserCommandHandler<TCommand> : ICommandHandler<TCommand, bool>
    where TCommand : ICommand<bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    protected UserCommandHandler(IUserRepository users, IUnitOfWork uow)
    {
        _users = users;
        _uow = uow;
    }

    protected abstract Guid ActorOf(TCommand command);
    protected abstract Guid TargetOf(TCommand command);
    protected abstract Result Apply(User target, TCommand command);

    /// <summary>
    /// A refusal that needs to look past the one account - today only "not the last active
    /// administrator". Runs before <see cref="Apply"/>, so nothing is half-applied when it fails.
    /// </summary>
    protected virtual Task<Result> Guard(User target, TCommand command, IUserRepository users, CancellationToken ct) =>
        Task.FromResult(Result.Ok());

    public async Task<Result<bool>> Handle(TCommand command, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, ActorOf(command), ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        // An erased account is not there to edit: its name, role and status are what is left of
        // somebody who asked to be gone, and renaming or reactivating it would bring them back.
        var target = await _users.GetById(new UserId(TargetOf(command)), ct);
        if (target is null || target.Status == UserStatus.Deleted)
            return Result<bool>.Fail(ApplicationErrors.UserNotFound);

        var guarded = await Guard(target, command, _users, ct);
        if (guarded.IsFailure) return Result<bool>.Fail(guarded.Error);

        var applied = Apply(target, command);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class UpdateUserHandler : UserCommandHandler<UpdateUserCommand>
{
    public UpdateUserHandler(IUserRepository users, IUnitOfWork uow) : base(users, uow) { }

    protected override Guid ActorOf(UpdateUserCommand c) => c.ActorId;
    protected override Guid TargetOf(UpdateUserCommand c) => c.UserId;

    /// <summary>
    /// The one path that can reach the last administrator in practice: an administrator editing
    /// their own account and choosing another role. Suspension and deletion of yourself are
    /// refused outright; demoting yourself was not.
    /// </summary>
    protected override async Task<Result> Guard(
        User target, UpdateUserCommand c, IUserRepository users, CancellationToken ct)
    {
        var role = Mapping.ToEnum<UserRole>(c.Role, "user.role");
        if (role.IsFailure || role.Value == UserRole.Administrator) return Result.Ok();

        return await UserAccess.IsLastActiveAdministrator(users, target, ct)
            ? Result.Fail(UserAccess.LastAdministrator)
            : Result.Ok();
    }

    protected override Result Apply(User target, UpdateUserCommand c)
    {
        var name = target.ChangeDisplayName(c.DisplayName);
        if (name.IsFailure) return name;

        var role = Mapping.ToEnum<UserRole>(c.Role, "user.role");
        return role.IsFailure ? role : target.ChangeRole(role.Value);
    }
}

/// <summary>
/// Suspension is the deletion story for users: an account that owns published work and audit
/// history cannot vanish without taking that history with it, so access is revoked instead.
/// An owner cannot suspend themselves — that would lock the instance out of its own admin.
/// </summary>
public sealed class SuspendUserHandler : UserCommandHandler<SuspendUserCommand>
{
    public SuspendUserHandler(IUserRepository users, IUnitOfWork uow) : base(users, uow) { }

    protected override Guid ActorOf(SuspendUserCommand c) => c.ActorId;
    protected override Guid TargetOf(SuspendUserCommand c) => c.UserId;

    /// <summary>
    /// Yourself is left to <see cref="Apply"/>, which says so in its own words; anybody else who is
    /// the last active administrator is refused here. The caller is an active administrator, so
    /// this holds by construction today - it is checked anyway, so the rule does not depend on
    /// the self-refusal staying exactly where it is.
    /// </summary>
    protected override async Task<Result> Guard(
        User target, SuspendUserCommand c, IUserRepository users, CancellationToken ct) =>
        c.ActorId != c.UserId && await UserAccess.IsLastActiveAdministrator(users, target, ct)
            ? Result.Fail(UserAccess.LastAdministrator)
            : Result.Ok();

    protected override Result Apply(User target, SuspendUserCommand c) =>
        c.ActorId == c.UserId
            ? Result.Fail(new Error("user.self_suspend", "An owner cannot suspend their own account."))
            : target.Suspend(c.Reason);
}

public sealed class ReactivateUserHandler : UserCommandHandler<ReactivateUserCommand>
{
    public ReactivateUserHandler(IUserRepository users, IUnitOfWork uow) : base(users, uow) { }

    protected override Guid ActorOf(ReactivateUserCommand c) => c.ActorId;
    protected override Guid TargetOf(ReactivateUserCommand c) => c.UserId;

    protected override Result Apply(User target, ReactivateUserCommand c) => target.Reactivate();
}

/// <summary>
/// Deletes an account, as far as an account here can be deleted: the person goes and the id
/// stays.
///
/// <para>A hard delete is not safe, and the reasons are all in the schema. The audit trail names
/// its actor by this id, every revision names its author by it, feedback a person moderated
/// carries it, and media is owned by it - with no foreign keys to cascade (ARCHITECTURE 05), a
/// removed row would leave every one of those pointing at nothing. So the account is erased
/// instead (<see cref="User.Erase"/>): address, name, password, second factor and passkeys
/// gone, the status says Deleted, sign-in is refused, and the user list stops showing it.</para>
///
/// <para>Refusals, in the order a person would hit them. Not yourself, for the reason
/// suspension refuses it. Not the last active administrator - which the self-refusal already
/// guarantees, since the caller is one and stays, but is checked by the same rule demotion and
/// suspension use. Not someone who owns a portfolio, because a portfolio is owned by exactly one
/// account and an erased one can never sign in to look after it; deleting the account would
/// strand the site, still published, with nobody able to change it.</para>
/// </summary>
public sealed class DeleteUserHandler : ICommandHandler<DeleteUserCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IPortfolioRepository _portfolios;
    private readonly ISignInSessionRepository _sessions;
    private readonly IUnitOfWork _uow;

    public DeleteUserHandler(
        IUserRepository users, IPortfolioRepository portfolios, ISignInSessionRepository sessions, IUnitOfWork uow)
    {
        _users = users;
        _portfolios = portfolios;
        _sessions = sessions;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeleteUserCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        if (c.ActorId == c.UserId)
            return Result<bool>.Fail(new Error("user.self_delete",
                "An administrator cannot delete their own account; another administrator has to."));

        // Already erased answers not-found, the same as an id that never existed: the account is
        // not in the list, and a second delete has nothing left to remove.
        var target = await _users.GetById(new UserId(c.UserId), ct);
        if (target is null || target.Status == UserStatus.Deleted)
            return Result<bool>.Fail(ApplicationErrors.UserNotFound);

        if (await UserAccess.IsLastActiveAdministrator(_users, target, ct))
            return Result<bool>.Fail(UserAccess.LastAdministrator);

        var owned = await _portfolios.ListByOwner(target.Id, ct);
        if (owned.Count > 0)
            return Result<bool>.Fail(new Error("user.owns_portfolio",
                owned.Count == 1
                    ? "This account still owns a portfolio; only its owner can delete it (Site settings, \"Delete the portfolio\"), and then the account can be deleted."
                    : $"This account still owns {owned.Count} portfolios; only its owner can delete them (Site settings, \"Delete the portfolio\"), and then the account can be deleted."));

        var erased = target.Erase();
        if (erased.IsFailure) return Result<bool>.Fail(erased.Error);

        // Where the person signed in from goes with the person. The turned stamp has already ended
        // every one of these sessions; what is left is a list of their devices and cities, which is
        // about them rather than about the history the id is kept for.
        await _sessions.Forget(target.Id, null, ct);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
