using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Media;

/// <summary>
/// The rendering detail of an image, which the model has carried since the facets landed and
/// nothing outside could set.
///
/// <para>Split into two commands rather than one. The focal point and the placeholder are
/// editorial - a person looks at the image and decides where its subject is. The transfer details
/// and the variants are produced by machinery: the uploader reads the byte count and the content
/// type from the file itself, and the resizer reports the widths it actually produced. Putting
/// both behind one route would let a person overwrite what the pipeline measured, and let the
/// pipeline overwrite what a person chose.</para>
/// </summary>
public sealed record SetMediaFramingCommand(
    Guid ActorId, Guid MediaId, decimal? FocalX, decimal? FocalY, string? Placeholder) : ICommand<bool>;

public sealed record SetMediaRenditionCommand(
    Guid ActorId, Guid MediaId, long? Bytes, string? ContentType, int? DurationMs,
    IReadOnlyList<MediaVariantDto>? Variants) : ICommand<bool>;

/// <summary>
/// The paperwork: what the owner calls the file, what it arrived as, what it hashes to, and what
/// licence it carries. Separate from framing and rendition because it is edited at a different
/// moment and by a different concern - a checksum is not a design decision.
/// </summary>
public sealed record SetMediaLibraryDetailsCommand(
    Guid ActorId, Guid MediaId, string? Title, string? OriginalFileName,
    string? Checksum, string? License, string? Attribution) : ICommand<bool>;

public abstract class MediaAssetCommandHandler<TCommand> : ICommandHandler<TCommand, bool>
    where TCommand : ICommand<bool>
{
    private readonly IMediaAssetRepository _media;
    private readonly IUnitOfWork _uow;

    protected MediaAssetCommandHandler(IMediaAssetRepository media, IUnitOfWork uow)
    {
        _media = media;
        _uow = uow;
    }

    protected abstract Guid ActorOf(TCommand command);
    protected abstract Guid MediaOf(TCommand command);
    protected abstract Result Apply(MediaAsset asset, TCommand command);

    /// <summary>
    /// Load, authorize, apply, save - in that order, in one place, through the same
    /// <c>MediaAccess.ForOwner</c> every other media command uses. A new command cannot forget
    /// the ownership check because no new command performs it.
    /// </summary>
    public async Task<Result<bool>> Handle(TCommand command, CancellationToken ct)
    {
        var asset = await MediaAccess.ForOwner(_media, MediaOf(command), ActorOf(command), ct);
        if (asset.IsFailure) return Result<bool>.Fail(asset.Error);

        var applied = Apply(asset.Value, command);
        if (applied.IsFailure) return Result<bool>.Fail(applied.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class SetMediaFramingHandler : MediaAssetCommandHandler<SetMediaFramingCommand>
{
    public SetMediaFramingHandler(IMediaAssetRepository media, IUnitOfWork uow)
        : base(media, uow) { }

    protected override Guid ActorOf(SetMediaFramingCommand c) => c.ActorId;
    protected override Guid MediaOf(SetMediaFramingCommand c) => c.MediaId;

    protected override Result Apply(MediaAsset asset, SetMediaFramingCommand c)
    {
        var focal = asset.SetFocalPoint(c.FocalX, c.FocalY);
        return focal.IsFailure ? focal : asset.SetPlaceholder(c.Placeholder);
    }
}

public sealed class SetMediaRenditionHandler : MediaAssetCommandHandler<SetMediaRenditionCommand>
{
    public SetMediaRenditionHandler(IMediaAssetRepository media, IUnitOfWork uow)
        : base(media, uow) { }

    protected override Guid ActorOf(SetMediaRenditionCommand c) => c.ActorId;
    protected override Guid MediaOf(SetMediaRenditionCommand c) => c.MediaId;

    protected override Result Apply(MediaAsset asset, SetMediaRenditionCommand c)
    {
        var transfer = asset.SetTransferDetails(c.Bytes, c.ContentType);
        if (transfer.IsFailure) return transfer;

        var duration = asset.SetDuration(c.DurationMs);
        if (duration.IsFailure) return duration;

        var variants = Mapping.All(c.Variants ?? Array.Empty<MediaVariantDto>(), dto =>
        {
            var format = Mapping.ToEnum<MediaVariantFormat>(dto.Format, "variant.format");
            return format.IsFailure
                ? Result<MediaVariant>.Fail(format.Error)
                : MediaVariant.Create(format.Value, dto.Width, dto.StorageKey, dto.Bytes);
        });

        return variants.IsFailure ? variants : asset.ReplaceVariants(variants.Value);
    }
}

public sealed class SetMediaLibraryDetailsHandler : MediaAssetCommandHandler<SetMediaLibraryDetailsCommand>
{
    public SetMediaLibraryDetailsHandler(IMediaAssetRepository media, IUnitOfWork uow)
        : base(media, uow) { }

    protected override Guid ActorOf(SetMediaLibraryDetailsCommand c) => c.ActorId;
    protected override Guid MediaOf(SetMediaLibraryDetailsCommand c) => c.MediaId;

    protected override Result Apply(MediaAsset asset, SetMediaLibraryDetailsCommand c) =>
        asset.SetLibraryDetails(c.Title, c.OriginalFileName, c.Checksum, c.License, c.Attribution);
}
