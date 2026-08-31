using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Taxonomy;

public sealed record ListDisciplinesQuery : IQuery<IReadOnlyList<DisciplineDto>>;

public sealed record GetDisciplineQuery(Guid DisciplineId) : IQuery<DisciplineDto>;

public sealed class ListDisciplinesHandler : IQueryHandler<ListDisciplinesQuery, IReadOnlyList<DisciplineDto>>
{
    private readonly IDisciplineRepository _repo;

    public ListDisciplinesHandler(IDisciplineRepository repo) => _repo = repo;

    public async Task<Result<IReadOnlyList<DisciplineDto>>> Handle(ListDisciplinesQuery q, CancellationToken ct)
    {
        var all = await _repo.List(ct);

        // Ordered by the taxonomy's own Order, which is what that field is for: the sequence
        // disciplines appear in is a decision taken once, not a sort argued at each call site.
        // Name breaks ties so the list is stable when two share an order.
        return Result<IReadOnlyList<DisciplineDto>>.Ok(all
            .OrderBy(d => d.Order)
            .ThenBy(d => d.Name, StringComparer.Ordinal)
            .Select(d => new DisciplineDto(d.Id.Value, d.Name, d.Slug.Value, d.Order))
            .ToList());
    }
}

public sealed class GetDisciplineHandler : IQueryHandler<GetDisciplineQuery, DisciplineDto>
{
    private readonly IDisciplineRepository _repo;

    public GetDisciplineHandler(IDisciplineRepository repo) => _repo = repo;

    public async Task<Result<DisciplineDto>> Handle(GetDisciplineQuery q, CancellationToken ct)
    {
        var discipline = await _repo.GetById(new DisciplineId(q.DisciplineId), ct);

        return discipline is null
            ? Result<DisciplineDto>.Fail(ApplicationErrors.DisciplineNotFound)
            : Result<DisciplineDto>.Ok(new DisciplineDto(
                discipline.Id.Value, discipline.Name, discipline.Slug.Value, discipline.Order));
    }
}
