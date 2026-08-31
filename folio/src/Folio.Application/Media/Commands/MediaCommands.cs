using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Media;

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

    public CreateMediaAssetHandler(IMediaAssetRepository media, IUserRepository users, IUnitOfWork uow)
    {
        _media = media;
        _users = users;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateMediaAssetCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<Guid>.Fail(actor.Error);

        var kind = Mapping.ToEnum<MediaKind>(c.Kind, "media.kind");
        if (kind.IsFailure) return Result<Guid>.Fail(kind.Error);

        var asset = MediaAsset.Create(actor.Value.Id, kind.Value, c.StorageKey, c.AltText, c.Width, c.Height,
            c.FocalX, c.FocalY, c.DurationMs, c.Placeholder, c.Bytes, c.ContentType);
        if (asset.IsFailure) return Result<Guid>.Fail(asset.Error);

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

    public UpdateMediaAssetHandler(IMediaAssetRepository media, IUnitOfWork uow)
    {
        _media = media;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(UpdateMediaAssetCommand c, CancellationToken ct)
    {
        var asset = await MediaAccess.ForOwner(_media, c.MediaId, c.ActorId, ct);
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
    private readonly IUnitOfWork _uow;

    public DeleteMediaAssetHandler(IMediaAssetRepository media, IReferenceGuard guard, IUnitOfWork uow)
    {
        _media = media;
        _guard = guard;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeleteMediaAssetCommand c, CancellationToken ct)
    {
        var asset = await MediaAccess.ForOwner(_media, c.MediaId, c.ActorId, ct);
        if (asset.IsFailure) return Result<bool>.Fail(asset.Error);

        // Covers, galleries and blocks reference this by id, and the database has no foreign key
        // to stop the delete — so the check has to be explicit or the page renders a broken image.
        var usages = await _guard.CountUsages(ReferencedResource.Media, c.MediaId, ct);
        if (usages > 0) return Result<bool>.Fail(ApplicationErrors.InUse("media", usages));

        _media.Remove(asset.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
