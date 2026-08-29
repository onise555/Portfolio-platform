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

        var applied = user.Value.SetPassword(hash.Value);
        if (applied.IsFailure) return Result<Guid>.Fail(applied.Error);

        _users.Add(user.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(user.Value.Id.Value);
    }
}

public sealed record UpdateUserCommand(Guid ActorId, Guid UserId, string DisplayName, string Role) : ICommand<bool>;
public sealed record SuspendUserCommand(Guid ActorId, Guid UserId, string? Reason) : ICommand<bool>;
public sealed record ReactivateUserCommand(Guid ActorId, Guid UserId) : ICommand<bool>;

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

    public async Task<Result<bool>> Handle(TCommand command, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, ActorOf(command), ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var target = await _users.GetById(new UserId(TargetOf(command)), ct);
        if (target is null) return Result<bool>.Fail(ApplicationErrors.UserNotFound);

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
