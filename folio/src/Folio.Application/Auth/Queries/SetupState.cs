using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Auth;

/// <summary>
/// Whether the instance is waiting for its first account.
///
/// <para>Registration is open exactly once, while no account exists (<c>RegisterUserHandler</c>),
/// and nothing told a login page that it was in that state - so a fresh install showed a sign-in
/// form for an account that could not exist yet. Anonymous by necessity: the person asking has no
/// account. It says one bit, and only the bit that a POST to the registration route would reveal
/// anyway; it names nobody and counts nothing.</para>
/// </summary>
public sealed record GetSetupStateQuery : IQuery<SetupStateDto>;

public sealed class GetSetupStateHandler : IQueryHandler<GetSetupStateQuery, SetupStateDto>
{
    private readonly IUserRepository _users;

    public GetSetupStateHandler(IUserRepository users) => _users = users;

    public async Task<Result<SetupStateDto>> Handle(GetSetupStateQuery q, CancellationToken ct) =>
        Result<SetupStateDto>.Ok(new SetupStateDto(!await _users.Any(ct)));
}
