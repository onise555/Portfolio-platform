using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Taxonomy;

public sealed record GetTechnologyQuery(Guid TechnologyId) : IQuery<TechnologyDto>;

public sealed class GetTechnologyHandler : IQueryHandler<GetTechnologyQuery, TechnologyDto>
{
    private readonly ITechnologyRepository _repo;
    private readonly IMediaAssetRepository _media;

    public GetTechnologyHandler(ITechnologyRepository repo, IMediaAssetRepository media)
    {
        _repo = repo;
        _media = media;
    }

    public async Task<Result<TechnologyDto>> Handle(GetTechnologyQuery q, CancellationToken ct)
    {
        var found = await _repo.GetById(new TechnologyId(q.TechnologyId), ct);
        if (found is null) return Result<TechnologyDto>.Fail(ApplicationErrors.TechnologyNotFound);
        return Result<TechnologyDto>.Ok((await TaxonomyMarks.WithUrls(_media, [EngagementProjection.ToDto(found)], ct))[0]);
    }
}

public sealed record GetToolQuery(Guid ToolId) : IQuery<ToolDto>;

public sealed class GetToolHandler : IQueryHandler<GetToolQuery, ToolDto>
{
    private readonly IToolRepository _repo;
    private readonly IMediaAssetRepository _media;

    public GetToolHandler(IToolRepository repo, IMediaAssetRepository media)
    {
        _repo = repo;
        _media = media;
    }

    public async Task<Result<ToolDto>> Handle(GetToolQuery q, CancellationToken ct)
    {
        var found = await _repo.GetById(new ToolId(q.ToolId), ct);
        if (found is null) return Result<ToolDto>.Fail(ApplicationErrors.ToolNotFound);
        return Result<ToolDto>.Ok((await TaxonomyMarks.WithUrls(_media, [EngagementProjection.ToDto(found)], ct))[0]);
    }
}

public sealed record GetTagQuery(Guid TagId) : IQuery<TagDto>;

public sealed class GetTagHandler : IQueryHandler<GetTagQuery, TagDto>
{
    private readonly ITagRepository _repo;

    public GetTagHandler(ITagRepository repo) => _repo = repo;

    public async Task<Result<TagDto>> Handle(GetTagQuery q, CancellationToken ct)
    {
        var found = await _repo.GetById(new TagId(q.TagId), ct);
        return found is null
            ? Result<TagDto>.Fail(ApplicationErrors.TagNotFound)
            : Result<TagDto>.Ok(new TagDto(found.Id.Value, found.Name, found.Slug.Value, found.Order));
    }
}
