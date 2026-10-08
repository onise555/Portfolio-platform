using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Taxonomy;

public sealed record ListTechnologiesQuery : IQuery<IReadOnlyList<TechnologyDto>>;

public sealed class ListTechnologiesHandler : IQueryHandler<ListTechnologiesQuery, IReadOnlyList<TechnologyDto>>
{
    private readonly ITechnologyRepository _repo;
    private readonly IMediaAssetRepository _media;

    public ListTechnologiesHandler(ITechnologyRepository repo, IMediaAssetRepository media)
    {
        _repo = repo;
        _media = media;
    }

    public async Task<Result<IReadOnlyList<TechnologyDto>>> Handle(ListTechnologiesQuery q, CancellationToken ct)
    {
        var all = await _repo.List(ct);
        return Result<IReadOnlyList<TechnologyDto>>.Ok(await TaxonomyMarks.WithUrls(_media,
            all.Select(EngagementProjection.ToDto).OrderBy(t => t.Order).ThenBy(t => t.Name).ToList(), ct));
    }
}

public sealed record ListToolsQuery : IQuery<IReadOnlyList<ToolDto>>;

public sealed class ListToolsHandler : IQueryHandler<ListToolsQuery, IReadOnlyList<ToolDto>>
{
    private readonly IToolRepository _repo;
    private readonly IMediaAssetRepository _media;

    public ListToolsHandler(IToolRepository repo, IMediaAssetRepository media)
    {
        _repo = repo;
        _media = media;
    }

    public async Task<Result<IReadOnlyList<ToolDto>>> Handle(ListToolsQuery q, CancellationToken ct)
    {
        var all = await _repo.List(ct);
        return Result<IReadOnlyList<ToolDto>>.Ok(await TaxonomyMarks.WithUrls(_media,
            all.Select(EngagementProjection.ToDto).OrderBy(t => t.Order).ThenBy(t => t.Name).ToList(), ct));
    }
}
