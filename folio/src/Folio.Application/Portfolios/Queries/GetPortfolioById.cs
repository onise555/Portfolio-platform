using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Portfolios;

public sealed record GetPortfolioByIdQuery(Guid ActorId, Guid PortfolioId) : IQuery<PortfolioAdminDto>;

/// <summary>Owner-facing: includes drafts, state and the feedback policy.</summary>
public sealed class GetPortfolioByIdHandler : IQueryHandler<GetPortfolioByIdQuery, PortfolioAdminDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly ITechnologyRepository _technologies;
    private readonly IUserRepository? _users;

    public GetPortfolioByIdHandler(IPortfolioRepository portfolios, ITechnologyRepository technologies, IUserRepository? users = null)
    {
        _portfolios = portfolios;
        _technologies = technologies;
        _users = users;
    }

    public async Task<Result<PortfolioAdminDto>> Handle(GetPortfolioByIdQuery query, CancellationToken ct)
    {
        // Someone who helps reads it too: the editor needs its faces and practices (docs/ROLES.md).
        var loaded = await PortfolioAccess.ForEditor(_portfolios, query.PortfolioId, query.ActorId, ct);
        if (loaded.IsFailure) return Result<PortfolioAdminDto>.Fail(loaded.Error);

        var names = await TechnologyNames.For(_technologies, loaded.Value, ct);
        var dto = PortfolioProjection.ToAdmin(loaded.Value, names);
        if (loaded.Value.OwnerId.Value != query.ActorId || _users is null)
            return Result<PortfolioAdminDto>.Ok(dto);

        // The owner sees who helps, by name: one read per person, and there are at most ten.
        var people = new List<CollaboratorDto>();
        foreach (var c in loaded.Value.Collaborators)
            if (await _users.GetById(c.User, ct) is { } u)
                people.Add(new CollaboratorDto(u.Id.Value, u.DisplayName, u.Email.Value, c.AddedAt));
        return Result<PortfolioAdminDto>.Ok(dto with { Collaborators = people });
    }
}
