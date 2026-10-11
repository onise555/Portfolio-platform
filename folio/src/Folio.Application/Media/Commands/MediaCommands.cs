using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Microsoft.Extensions.Logging;

namespace Folio.Application.Media;

public sealed record CreateMediaAssetCommand(
    Guid ActorId, string Kind, string StorageKey, string? AltText, int? Width, int? Height,
    int? DurationMs = null, decimal? FocalX = null, decimal? FocalY = null,
    string? Placeholder = null, long? Bytes = null, string? ContentType = null) : ICommand<Guid>;

public sealed class CreateMediaAssetHandler : ICommandHandler<CreateMediaAssetCommand, Guid>
{
    private readonly IMediaAssetRepository _media;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly MediaLibraryLimit? _limit;

    public CreateMediaAssetHandler(IMediaAssetRepository media, IUserRepository users, IUnitOfWork uow,
        MediaLibraryLimit? limit = null)
    {
        _media = media;
        _users = users;
        _uow = uow;
        _limit = limit;
    }

    public async Task<Result<Guid>> Handle(CreateMediaAssetCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveAdministrator(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<Guid>.Fail(actor.Error);

        var kind = Mapping.ToEnum<MediaKind>(c.Kind, "media.kind");
        if (kind.IsFailure) return Result<Guid>.Fail(kind.Error);

        var asset = MediaAsset.Create(actor.Value.Id, kind.Value, c.StorageKey, c.AltText, c.Width, c.Height,
            c.FocalX, c.FocalY, c.DurationMs, c.Placeholder, c.Bytes, c.ContentType);
        if (asset.IsFailure) return Result<Guid>.Fail(asset.Error);

        var room = await MediaRoom.Fits(_media, _limit, actor.Value.Id, c.Bytes ?? 0, 0, ct);
        if (room.IsFailure) return Result<Guid>.Fail(room.Error);

        _media.Add(asset.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(asset.Value.Id.Value);
    }
}

public sealed record UpdateMediaAssetCommand(
    Guid ActorId, Guid MediaId, string? AltText, int? Width, int? Height) : ICommand<bool>;

public sealed class UpdateMediaAssetHandler : ICommandHandler<UpdateMediaAssetCommand, bool>
{
    private readonly IMediaAssetRepository _media;
    private readonly IUnitOfWork _uow;

    private readonly IPortfolioRepository? _portfolios;

    public UpdateMediaAssetHandler(IMediaAssetRepository media, IUnitOfWork uow, IPortfolioRepository? portfolios = null)
    {
        _portfolios = portfolios;
        _media = media;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateMediaAssetCommand c, CancellationToken ct)
    {
        var asset = await MediaAccess.ForEditor(_media, _portfolios, c.MediaId, c.ActorId, ct);
        if (asset.IsFailure) return Result<bool>.Fail(asset.Error);

        var alt = asset.Value.UpdateAltText(c.AltText);
        if (alt.IsFailure) return Result<bool>.Fail(alt.Error);

        var dimensions = asset.Value.UpdateDimensions(c.Width, c.Height);
        if (dimensions.IsFailure) return Result<bool>.Fail(dimensions.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed record DeleteMediaAssetCommand(Guid ActorId, Guid MediaId) : ICommand<bool>;

public sealed class DeleteMediaAssetHandler : ICommandHandler<DeleteMediaAssetCommand, bool>
{
    private readonly IMediaAssetRepository _media;
    private readonly IReferenceGuard _guard;
    private readonly IMediaStorage _storage;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<DeleteMediaAssetHandler> _logger;

    public DeleteMediaAssetHandler(
        IMediaAssetRepository media, IReferenceGuard guard, IMediaStorage storage,
        IUnitOfWork uow, ILogger<DeleteMediaAssetHandler> logger)
    {
        _media = media;
        _guard = guard;
        _storage = storage;
        _uow = uow;
        _logger = logger;
    }

    public async Task<Result<bool>> Handle(DeleteMediaAssetCommand c, CancellationToken ct)
    {
        var asset = await MediaAccess.ForOwner(_media, c.MediaId, c.ActorId, ct);
        if (asset.IsFailure) return Result<bool>.Fail(asset.Error);

        // Covers, galleries and blocks reference this by id, and the database has no foreign key
        // to stop the delete — so the check has to be explicit or the page renders a broken image.
        var usages = await _guard.CountUsages(ReferencedResource.Media, c.MediaId, ct);
        if (usages > 0) return Result<bool>.Fail(ApplicationErrors.InUse("media.in_use", usages));

        // Keys read before the row goes, because afterwards there is nothing left to read them
        // from. The original plus every derived variant: the variants are separate files with
        // their own keys, so deleting only the original would leave four resized copies of the
        // picture being served.
        var keys = new List<string> { asset.Value.StorageKey };
        keys.AddRange(asset.Value.Variants.Select(v => v.StorageKey));
        keys.AddRange(asset.Value.Captions.Select(t => t.StorageKey));

        _media.Remove(asset.Value);
        await _uow.SaveChangesAsync(ct);

        // Only the row was ever deleted. /media/{**storageKey} answers from storage without
        // consulting the database at all, and sets a year of immutable caching, so a deleted
        // asset stayed downloadable forever by anyone who had once seen the URL. IMediaStorage
        // has had a Delete since it was written; its one caller was the rollback path of a
        // failed upload.
        //
        // After the commit, not before: the reference guard above has already proved nothing
        // renders these bytes, so a file left behind is a leak that can be swept, while bytes
        // deleted before a failed save would be a page pointing at a picture that no longer
        // exists. Per key, so one locked file does not strand the rest.
        foreach (var key in keys)
        {
            try
            {
                await _storage.Delete(key, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(ex,
                    "Media asset {MediaId} was deleted but its file {StorageKey} could not be "
                    + "removed. The bytes are still on disk and still served.", c.MediaId, key);
            }
        }

        return Result<bool>.Ok(true);
    }
}
