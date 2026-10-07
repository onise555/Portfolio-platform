using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Users;

public sealed record GetUserQuery(Guid ActorId, Guid UserId) : IQuery<UserDto>;

public sealed class GetUserHandler : IQueryHandler<GetUserQuery, UserDto>
{
    private readonly IUserRepository _users;

    public GetUserHandler(IUserRepository users) => _users = users;

    public async Task<Result<UserDto>> Handle(GetUserQuery q, CancellationToken ct)
    {
        // A user record carries an email address; reading one is an owner action.
        var actor = await UserAccess.RequireActiveAdministrator(_users, q.ActorId, ct);
        if (actor.IsFailure) return Result<UserDto>.Fail(actor.Error);

        var user = await _users.GetById(new UserId(q.UserId), ct);
        return user is null
            ? Result<UserDto>.Fail(ApplicationErrors.UserNotFound)
            : Result<UserDto>.Ok(EngagementProjection.ToDto(user));
    }
}

public sealed record ListUsersQuery(Guid ActorId) : IQuery<IReadOnlyList<UserDto>>;

public sealed class ListUsersHandler : IQueryHandler<ListUsersQuery, IReadOnlyList<UserDto>>
{
    private readonly IUserRepository _users;

    public ListUsersHandler(IUserRepository users) => _users = users;

    public async Task<Result<IReadOnlyList<UserDto>>> Handle(ListUsersQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, q.ActorId, ct);
        if (actor.IsFailure) return Result<IReadOnlyList<UserDto>>.Fail(actor.Error);

        var all = await _users.List(ct);
        return Result<IReadOnlyList<UserDto>>.Ok(all.Select(EngagementProjection.ToDto).ToList());
    }
}

/// <summary>Your own account. Any active user may read theirs; nobody reads another's through this.</summary>
public sealed record GetMyAccountQuery(Guid ActorId) : IQuery<AccountDto>;

public sealed class GetMyAccountHandler : IQueryHandler<GetMyAccountQuery, AccountDto>
{
    private readonly IUserRepository _users;

    public GetMyAccountHandler(IUserRepository users) => _users = users;

    public async Task<Result<AccountDto>> Handle(GetMyAccountQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, q.ActorId, ct);
        return actor.IsFailure
            ? Result<AccountDto>.Fail(actor.Error)
            : Result<AccountDto>.Ok(EngagementProjection.ToAccount(actor.Value));
    }
}
