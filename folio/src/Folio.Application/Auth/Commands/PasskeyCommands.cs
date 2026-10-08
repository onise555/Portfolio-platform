using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Users;

namespace Folio.Application.Auth;

// SPEC 7.2 puts passkeys ahead of TOTP and well ahead of the password. These are the four calls
// a browser makes: two to enrol an authenticator, two to sign in with one.

public sealed record BeginPasskeyRegistrationCommand(Guid ActorId) : ICommand<CeremonyStartDto>;

public sealed record CompletePasskeyRegistrationCommand(
    Guid ActorId, Guid Handle, string ResponseJson, string? Name) : ICommand<bool>;

public sealed record BeginPasskeyAuthenticationCommand : ICommand<CeremonyStartDto>;

public sealed record CompletePasskeyAuthenticationCommand(Guid Handle, string ResponseJson)
    : ICommand<SignedInUserDto>;

public sealed record ListPasskeysQuery(Guid ActorId) : IQuery<IReadOnlyList<PasskeyDto>>;

public sealed record RemovePasskeyCommand(Guid ActorId, string CredentialId) : ICommand<bool>;

public sealed record RenamePasskeyCommand(Guid ActorId, string CredentialId, string? Name) : ICommand<bool>;

public sealed class BeginPasskeyRegistrationHandler
    : ICommandHandler<BeginPasskeyRegistrationCommand, CeremonyStartDto>
{
    private readonly IUserRepository _users;
    private readonly IPasskeyCeremony _ceremony;

    public BeginPasskeyRegistrationHandler(IUserRepository users, IPasskeyCeremony ceremony)
    {
        _users = users;
        _ceremony = ceremony;
    }

    public async Task<Result<CeremonyStartDto>> Handle(
        BeginPasskeyRegistrationCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<CeremonyStartDto>.Fail(actor.Error);

        var started = await _ceremony.BeginRegistration(actor.Value, ct);

        return started.IsFailure
            ? Result<CeremonyStartDto>.Fail(started.Error)
            : Result<CeremonyStartDto>.Ok(new CeremonyStartDto(started.Value.Handle, started.Value.OptionsJson));
    }
}

public sealed class CompletePasskeyRegistrationHandler
    : ICommandHandler<CompletePasskeyRegistrationCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IPasskeyCeremony _ceremony;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public CompletePasskeyRegistrationHandler(
        IUserRepository users, IPasskeyCeremony ceremony, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _ceremony = ceremony;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(CompletePasskeyRegistrationCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        var credential = await _ceremony.CompleteRegistration(c.Handle, c.ResponseJson, ct);
        if (credential.IsFailure) return Result<bool>.Fail(credential.Error);

        var passkey = Passkey.Create(
            credential.Value.CredentialId, credential.Value.PublicKey,
            credential.Value.SignCount, credential.Value.AaGuid, c.Name, _clock.UtcNow);
        if (passkey.IsFailure) return Result<bool>.Fail(passkey.Error);

        var added = actor.Value.AddPasskey(passkey.Value);
        if (added.IsFailure) return Result<bool>.Fail(added.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class BeginPasskeyAuthenticationHandler
    : ICommandHandler<BeginPasskeyAuthenticationCommand, CeremonyStartDto>
{
    private readonly IPasskeyCeremony _ceremony;

    public BeginPasskeyAuthenticationHandler(IPasskeyCeremony ceremony) => _ceremony = ceremony;

    public async Task<Result<CeremonyStartDto>> Handle(
        BeginPasskeyAuthenticationCommand c, CancellationToken ct)
    {
        var started = await _ceremony.BeginAuthentication(ct);

        return started.IsFailure
            ? Result<CeremonyStartDto>.Fail(started.Error)
            : Result<CeremonyStartDto>.Ok(new CeremonyStartDto(started.Value.Handle, started.Value.OptionsJson));
    }
}

public sealed class CompletePasskeyAuthenticationHandler
    : ICommandHandler<CompletePasskeyAuthenticationCommand, SignedInUserDto>
{
    private readonly IUserRepository _users;
    private readonly IPasskeyCeremony _ceremony;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public CompletePasskeyAuthenticationHandler(
        IUserRepository users, IPasskeyCeremony ceremony, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _users = users;
        _ceremony = ceremony;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<SignedInUserDto>> Handle(
        CompletePasskeyAuthenticationCommand c, CancellationToken ct)
    {
        User? signedIn = null;
        Passkey? used = null;

        var verified = await _ceremony.CompleteAuthentication(c.Handle, c.ResponseJson,
            async credentialId =>
            {
                signedIn = await _users.ByPasskey(credentialId, ct);
                used = signedIn?.FindPasskey(credentialId);
                return (signedIn, used);
            }, ct);

        if (verified.IsFailure) return Result<SignedInUserDto>.Fail(verified.Error);

        if (signedIn is null || used is null)
            return Result<SignedInUserDto>.Fail(
                new Error("passkey.rejected", "That passkey is not registered."));

        // Suspension is checked after the signature, not before: answering differently for a
        // suspended account would confirm that the account exists to whoever holds the key.
        if (signedIn.Status != UserStatus.Active)
            return Result<SignedInUserDto>.Fail(ApplicationErrors.UserSuspended);

        // The counter check that detects a cloned authenticator. It is a domain rule, so it
        // lives on the aggregate rather than in the ceremony.
        var counted = used.RecordUse(verified.Value.SignCount, _clock.UtcNow);
        if (counted.IsFailure) return Result<SignedInUserDto>.Fail(counted.Error);

        var recorded = signedIn.RecordSignIn(_clock);
        if (recorded.IsFailure) return Result<SignedInUserDto>.Fail(recorded.Error);

        await _uow.SaveChangesAsync(ct);

        return Result<SignedInUserDto>.Ok(new SignedInUserDto(
            signedIn.Id.Value, signedIn.Email.Value, signedIn.DisplayName, signedIn.Role.ToString(),
            signedIn.SecurityStamp));
    }
}

public sealed class ListPasskeysHandler : IQueryHandler<ListPasskeysQuery, IReadOnlyList<PasskeyDto>>
{
    private readonly IUserRepository _users;

    public ListPasskeysHandler(IUserRepository users) => _users = users;

    public async Task<Result<IReadOnlyList<PasskeyDto>>> Handle(ListPasskeysQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, q.ActorId, ct);
        if (actor.IsFailure) return Result<IReadOnlyList<PasskeyDto>>.Fail(actor.Error);

        // The public key is deliberately not returned. It is not secret, but nothing a client
        // does needs it, and a list endpoint is not the place to hand out key material.
        return Result<IReadOnlyList<PasskeyDto>>.Ok(actor.Value.Passkeys
            .OrderByDescending(p => p.LastUsedAt ?? p.CreatedAt)
            .Select(p => new PasskeyDto(
                Convert.ToBase64String(p.CredentialId), p.Name, p.CreatedAt, p.LastUsedAt))
            .ToList());
    }
}

public sealed class RemovePasskeyHandler : ICommandHandler<RemovePasskeyCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public RemovePasskeyHandler(IUserRepository users, IUnitOfWork uow)
    {
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RemovePasskeyCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        byte[] credentialId;
        try
        {
            credentialId = Convert.FromBase64String(c.CredentialId);
        }
        catch (FormatException)
        {
            return Result<bool>.Fail(new Error("passkey.not_found", "No such passkey is registered."));
        }

        var removed = actor.Value.RemovePasskey(credentialId);
        if (removed.IsFailure) return Result<bool>.Fail(removed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>
/// Renames one of the caller's own passkeys - "Passkey" is what an authenticator is called when
/// nobody named it at enrolment, and a list of three of those is a list nobody can prune.
///
/// <para>Found the way removal finds it: on the signed-in account and nowhere else. A credential
/// id belonging to somebody else is simply not in this account's list, so it answers not-found
/// exactly as an id that exists nowhere does, and the route cannot be used to ask which
/// credentials are registered.</para>
/// </summary>
public sealed class RenamePasskeyHandler : ICommandHandler<RenamePasskeyCommand, bool>
{
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;

    public RenamePasskeyHandler(IUserRepository users, IUnitOfWork uow)
    {
        _users = users;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RenamePasskeyCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<bool>.Fail(actor.Error);

        byte[] credentialId;
        try
        {
            credentialId = Convert.FromBase64String(c.CredentialId);
        }
        catch (FormatException)
        {
            return Result<bool>.Fail(new Error("passkey.not_found", "No such passkey is registered."));
        }

        // No security stamp here, unlike removal: a name changes what the list says, not what
        // the device can do, so every session carries on.
        var renamed = actor.Value.RenamePasskey(credentialId, c.Name);
        if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
