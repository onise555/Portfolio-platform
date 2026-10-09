using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Media;

/// <summary>
/// Where one asset is used: the places behind "still used in N places", so the owner can go and
/// change them before deleting the file. The owner's own asset only; somebody else's answers
/// not-found, as every media read does.
/// </summary>
public sealed record ListMediaUsagesQuery(Guid ActorId, Guid MediaId) : IQuery<IReadOnlyList<UsageDto>>;

public sealed class ListMediaUsagesHandler : IQueryHandler<ListMediaUsagesQuery, IReadOnlyList<UsageDto>>
{
    private readonly IMediaAssetRepository _media;
    private readonly IUsageReader _usages;

    private readonly IPortfolioRepository? _portfolios;

    public ListMediaUsagesHandler(IMediaAssetRepository media, IUsageReader usages, IPortfolioRepository? portfolios = null)
    {
        _portfolios = portfolios;
        _media = media;
        _usages = usages;
    }

    public async Task<Result<IReadOnlyList<UsageDto>>> Handle(ListMediaUsagesQuery q, CancellationToken ct)
    {
        var asset = await MediaAccess.ForEditor(_media, _portfolios, q.MediaId, q.ActorId, ct);
        if (asset.IsFailure) return Result<IReadOnlyList<UsageDto>>.Fail(asset.Error);

        return Result<IReadOnlyList<UsageDto>>.Ok(
            await _usages.Find(ReferencedResource.Media, asset.Value.Id.Value, ct));
    }
}
