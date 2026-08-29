using Folio.Application.Abstractions;
using Folio.Domain.Common;

namespace Folio.Application.Auth;

public sealed record RequestPasswordResetCommand(string Email) : ICommand<bool>;

/// <summary>
/// Always answers success, whether or not the address exists. Anything else turns the reset
/// form into the account-enumeration oracle the login form was carefully designed not to be.
///
/// <para>The token leaves through the outbox as <c>PasswordResetRequested</c>. Until the email
/// handler exists (stage 3) it can be read from the Outbox table — documented rather than
/// pretended away.</para>
/// </summary>
public sealed class RequestPasswordResetHandler : ICommandHandler<RequestPasswordResetCommand, bool>
{
    private static readonly TimeSpan ValidFor = TimeSpan.FromHours(1);

    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public RequestPasswordResetHandler(IUserRepository users, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(RequestPasswordResetCommand c, CancellationToken ct)
    {
        var email = EmailAddress.Create(c.Email);
        if (email.IsFailure) return Result<bool>.Ok(true);

        var user = await _users.GetByEmail(email.Value.Value, ct);
        if (user is null) return Result<bool>.Ok(true);

        var started = user.BeginPasswordReset(_clock, ValidFor);
        if (started.IsFailure) return Result<bool>.Ok(true);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
