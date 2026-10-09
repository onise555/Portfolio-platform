using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Media;

/// <summary>
/// The library at a glance, as its filter chips and its line of room read it: how many files of
/// each kind, how many nothing uses, what they weigh and what the library may hold. Counted over
/// the whole library, not a page of it. A collaborator reads the owner's library, the one their
/// uploads go into (docs/ROLES.md).
/// </summary>
public sealed record GetMediaSummaryQuery(Guid ActorId) : IQuery<MediaSummaryDto>;

public sealed class GetMediaSummaryHandler : IQueryHandler<GetMediaSummaryQuery, MediaSummaryDto>
{
    private readonly IMediaAssetRepository _media;
    private readonly IUserRepository _users;
    private readonly IReferenceGuard _guard;
    private readonly IPortfolioRepository? _portfolios;
    private readonly MediaLibraryLimit? _limit;

    public GetMediaSummaryHandler(IMediaAssetRepository media, IUserRepository users, IReferenceGuard guard,
        IPortfolioRepository? portfolios = null, MediaLibraryLimit? limit = null)
    {
        _media = media;
        _users = users;
        _guard = guard;
        _portfolios = portfolios;
        _limit = limit;
    }

    public async Task<Result<MediaSummaryDto>> Handle(GetMediaSummaryQuery q, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, q.ActorId, ct);
        if (actor.IsFailure) return Result<MediaSummaryDto>.Fail(actor.Error);

        var library = await MediaAccess.LibraryOf(_portfolios, q.ActorId, ct);
        var all = await _media.Weigh(library, ct);
        IReadOnlyDictionary<Guid, int> usages = all.Count == 0
            ? new Dictionary<Guid, int>()
            : await _guard.CountMediaUsages(all.Select(m => m.Id.Value).ToList(), ct);

        return Result<MediaSummaryDto>.Ok(new MediaSummaryDto(
            all.Count,
            all.Count(m => m.Kind == MediaKind.Image),
            all.Count(m => m.Kind == MediaKind.Video),
            all.Count(m => m.Kind == MediaKind.Model),
            all.Count(m => usages.GetValueOrDefault(m.Id.Value) == 0),
            all.Sum(m => m.Bytes),
            _limit?.Bytes));
    }
}
