using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Auth;

public sealed record CompletePasswordResetCommand(string Email, string Token, string NewPassword)
    : ICommand<bool>;

public sealed class CompletePasswordResetHandler : ICommandHandler<CompletePasswordResetCommand, bool>
{
    private static readonly Error Invalid = new("auth.reset_invalid", "This reset link is not valid.");

    private readonly IUserRepository _users;
    private readonly IPasswordHasher _hasher;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public CompletePasswordResetHandler(
        IUserRepository users, IPasswordHasher hasher, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _hasher = hasher;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(CompletePasswordResetCommand c, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(c.NewPassword) || c.NewPassword.Length < SetPasswordHandler.MinimumLength)
            return Result<bool>.Fail(new Error("user.password_weak",
                $"A password must be at least {SetPasswordHandler.MinimumLength} characters."));

        var email = EmailAddress.Create(c.Email);
        if (email.IsFailure) return Result<bool>.Fail(Invalid);

        var user = await _users.GetByEmail(email.Value.Value, ct);
        if (user is null) return Result<bool>.Fail(Invalid);

        var hash = PasswordHash.FromHashed(_hasher.Hash(c.NewPassword));
        if (hash.IsFailure) return Result<bool>.Fail(hash.Error);

        var completed = user.CompletePasswordReset(c.Token, hash.Value, _clock);
        if (completed.IsFailure) return Result<bool>.Fail(completed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
