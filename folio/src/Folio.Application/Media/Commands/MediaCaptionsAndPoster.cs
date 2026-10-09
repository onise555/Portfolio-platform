using System.Text;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Media;

/// <summary>A WebVTT track for a video, in one language; the same language again replaces.</summary>
public sealed record AddMediaCaptionsCommand(
    Guid ActorId, Guid MediaId, Stream Content, string Language, string? Label) : ICommand<MediaAssetDto>;

public sealed class AddMediaCaptionsHandler : ICommandHandler<AddMediaCaptionsCommand, MediaAssetDto>
{
    public const int MaxBytes = 1024 * 1024;

    private readonly IMediaStorage _storage;
    private readonly IMediaAssetRepository _media;
    private readonly IUnitOfWork _uow;

    private readonly IPortfolioRepository? _portfolios;

    public AddMediaCaptionsHandler(IMediaStorage storage, IMediaAssetRepository media, IUnitOfWork uow, IPortfolioRepository? portfolios = null)
    {
        _portfolios = portfolios;
        _storage = storage;
        _media = media;
        _uow = uow;
    }

    public async Task<Result<MediaAssetDto>> Handle(AddMediaCaptionsCommand c, CancellationToken ct)
    {
        var asset = await MediaAccess.ForEditor(_media, _portfolios, c.MediaId, c.ActorId, ct);
        if (asset.IsFailure) return Result<MediaAssetDto>.Fail(asset.Error);

        // Read whole: a track is a few kilobytes of text, and the check below needs its head.
        using var buffer = new MemoryStream();
        await c.Content.CopyToAsync(buffer, ct);
        if (buffer.Length > MaxBytes)
            return Result<MediaAssetDto>.Fail(new Error("media.captions_too_large", "A subtitle track is at most 1 MB."));

        var bytes = buffer.ToArray();
        // A byte-order mark is not part of the format and would hide the signature from storage.
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) bytes = bytes[3..];
        if (bytes.Length < 6 || Encoding.ASCII.GetString(bytes, 0, 6) != "WEBVTT")
            return Result<MediaAssetDto>.Fail(new Error("media.captions_format",
                "Subtitles are a WebVTT file: it starts with the word WEBVTT. SRT and others are not read."));

        // The track's own record first - a bad language tag fails before anything is written.
        var probe = CaptionTrack.Create(c.Language, c.Label, "pending");
        if (probe.IsFailure) return Result<MediaAssetDto>.Fail(probe.Error);
        if (asset.Value.Kind != MediaKind.Video)
            return Result<MediaAssetDto>.Fail(new Error("media.captions_kind", "Only a video carries subtitles."));

        var stored = await _storage.Save(new MemoryStream(bytes), "captions.vtt", ct);
        if (stored.IsFailure) return Result<MediaAssetDto>.Fail(stored.Error);

        var track = CaptionTrack.Create(c.Language, c.Label, stored.Value.StorageKey);
        if (track.IsFailure)
        {
            await _storage.Delete(stored.Value.StorageKey, ct);
            return Result<MediaAssetDto>.Fail(track.Error);
        }

        var previous = asset.Value.Captions
            .FirstOrDefault(t => string.Equals(t.Language, track.Value.Language, StringComparison.OrdinalIgnoreCase))?.StorageKey;

        var added = asset.Value.AddCaptions(track.Value);
        if (added.IsFailure)
        {
            await _storage.Delete(stored.Value.StorageKey, ct);
            return Result<MediaAssetDto>.Fail(added.Error);
        }

        await _uow.SaveChangesAsync(ct);

        // After the commit, like a deleted asset's bytes: the row no longer names the old file.
        if (previous is not null) await _storage.Delete(previous, ct);

        return Result<MediaAssetDto>.Ok(EngagementProjection.ToDto(asset.Value));
    }
}

public sealed record RemoveMediaCaptionsCommand(Guid ActorId, Guid MediaId, string Language) : ICommand<bool>;

public sealed class RemoveMediaCaptionsHandler : ICommandHandler<RemoveMediaCaptionsCommand, bool>
{
    private readonly IMediaStorage _storage;
    private readonly IMediaAssetRepository _media;
    private readonly IUnitOfWork _uow;

    private readonly IPortfolioRepository? _portfolios;

    public RemoveMediaCaptionsHandler(IMediaStorage storage, IMediaAssetRepository media, IUnitOfWork uow, IPortfolioRepository? portfolios = null)
    {
        _portfolios = portfolios;
        _storage = storage;
        _media = media;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RemoveMediaCaptionsCommand c, CancellationToken ct)
    {
        var asset = await MediaAccess.ForEditor(_media, _portfolios, c.MediaId, c.ActorId, ct);
        if (asset.IsFailure) return Result<bool>.Fail(asset.Error);

        var key = asset.Value.Captions
            .FirstOrDefault(t => string.Equals(t.Language, c.Language?.Trim(), StringComparison.OrdinalIgnoreCase))?.StorageKey;

        var removed = asset.Value.RemoveCaptions(c.Language);
        if (removed.IsFailure) return Result<bool>.Fail(removed.Error);

        await _uow.SaveChangesAsync(ct);
        if (key is not null) await _storage.Delete(key, ct);

        return Result<bool>.Ok(true);
    }
}

/// <summary>The still shown before a video plays: an image from the owner's library, or null to clear it.</summary>
public sealed record SetMediaPosterCommand(Guid ActorId, Guid MediaId, Guid? PosterId) : ICommand<bool>;

public sealed class SetMediaPosterHandler : ICommandHandler<SetMediaPosterCommand, bool>
{
    private readonly IMediaAssetRepository _media;
    private readonly IUnitOfWork _uow;

    private readonly IPortfolioRepository? _portfolios;

    public SetMediaPosterHandler(IMediaAssetRepository media, IUnitOfWork uow, IPortfolioRepository? portfolios = null)
    {
        _portfolios = portfolios;
        _media = media;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SetMediaPosterCommand c, CancellationToken ct)
    {
        var asset = await MediaAccess.ForEditor(_media, _portfolios, c.MediaId, c.ActorId, ct);
        if (asset.IsFailure) return Result<bool>.Fail(asset.Error);

        MediaId? poster = null;
        if (c.PosterId is { } posterId)
        {
            var still = await MediaAccess.ForEditor(_media, _portfolios, posterId, c.ActorId, ct);
            if (still.IsFailure) return Result<bool>.Fail(still.Error);
            if (still.Value.Kind != MediaKind.Image)
                return Result<bool>.Fail(new Error("media.poster_image", "A poster is a still: pick an image from the library."));
            poster = still.Value.Id;
        }

        var set = asset.Value.SetPoster(poster);
        if (set.IsFailure) return Result<bool>.Fail(set.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}
