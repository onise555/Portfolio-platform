using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Media;

namespace Folio.Application.Media;

/// <summary>Begins a chunked upload: the owner says how big the file is and gets back how to cut it.</summary>
public sealed record BeginMediaUploadCommand(Guid ActorId, string? FileName, long TotalBytes, int? PartBytes) : ICommand<MediaUploadDto>;

public sealed class BeginMediaUploadHandler : ICommandHandler<BeginMediaUploadCommand, MediaUploadDto>
{
    private readonly IMediaUploadRepository _uploads;
    private readonly IUserRepository _users;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;
    private readonly IMediaAssetRepository? _media;
    private readonly IPortfolioRepository? _portfolios;
    private readonly MediaLibraryLimit? _limit;

    public BeginMediaUploadHandler(IMediaUploadRepository uploads, IUserRepository users, IUnitOfWork uow, IDateTimeProvider clock,
        IMediaAssetRepository? media = null, IPortfolioRepository? portfolios = null, MediaLibraryLimit? limit = null)
    {
        _uploads = uploads;
        _users = users;
        _uow = uow;
        _clock = clock;
        _media = media;
        _portfolios = portfolios;
        _limit = limit;
    }

    public async Task<Result<MediaUploadDto>> Handle(BeginMediaUploadCommand c, CancellationToken ct)
    {
        var actor = await UserAccess.RequireActiveUser(_users, c.ActorId, ct);
        if (actor.IsFailure) return Result<MediaUploadDto>.Fail(actor.Error);

        var upload = MediaUpload.Begin(actor.Value.Id, c.FileName, c.TotalBytes, c.PartBytes, _clock.UtcNow);
        if (upload.IsFailure) return Result<MediaUploadDto>.Fail(upload.Error);

        // The size is said up front, so a file the library has no room for is refused before a
        // single part is sent, not after two hundred megabytes of them.
        if (_media is not null)
        {
            var library = await MediaAccess.LibraryOf(_portfolios, c.ActorId, ct);
            var room = await MediaRoom.Fits(_media, _limit, library, c.TotalBytes, 0, ct);
            if (room.IsFailure) return Result<MediaUploadDto>.Fail(room.Error);
        }

        _uploads.Add(upload.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<MediaUploadDto>.Ok(UploadAccess.ToDto(upload.Value));
    }
}

public sealed record GetMediaUploadQuery(Guid ActorId, Guid UploadId) : IQuery<MediaUploadDto>;

public sealed class GetMediaUploadHandler : IQueryHandler<GetMediaUploadQuery, MediaUploadDto>
{
    private readonly IMediaUploadRepository _uploads;

    public GetMediaUploadHandler(IMediaUploadRepository uploads) => _uploads = uploads;

    public async Task<Result<MediaUploadDto>> Handle(GetMediaUploadQuery q, CancellationToken ct)
    {
        var upload = await UploadAccess.ForOwner(_uploads, q.UploadId, q.ActorId, ct);
        return upload.IsFailure ? Result<MediaUploadDto>.Fail(upload.Error) : Result<MediaUploadDto>.Ok(UploadAccess.ToDto(upload.Value));
    }
}

/// <summary>One part, whole. Its length has to be what the receipt says for that index.</summary>
public sealed record ReceiveMediaUploadPartCommand(Guid ActorId, Guid UploadId, int Index, Stream Content) : ICommand<MediaUploadDto>;

public sealed class ReceiveMediaUploadPartHandler : ICommandHandler<ReceiveMediaUploadPartCommand, MediaUploadDto>
{
    private readonly IMediaUploadRepository _uploads;
    private readonly IUploadStaging _staging;
    private readonly IUnitOfWork _uow;

    public ReceiveMediaUploadPartHandler(IMediaUploadRepository uploads, IUploadStaging staging, IUnitOfWork uow)
    {
        _uploads = uploads;
        _staging = staging;
        _uow = uow;
    }

    public async Task<Result<MediaUploadDto>> Handle(ReceiveMediaUploadPartCommand c, CancellationToken ct)
    {
        var upload = await UploadAccess.ForOwner(_uploads, c.UploadId, c.ActorId, ct);
        if (upload.IsFailure) return Result<MediaUploadDto>.Fail(upload.Error);

        var expected = upload.Value.ExpectedLength(c.Index);
        if (expected.IsFailure) return Result<MediaUploadDto>.Fail(expected.Error);

        // Read at most one byte more than expected: enough to tell a long part from a right one
        // without holding an oversize body in memory.
        using var buffer = new MemoryStream();
        var window = new byte[81920];
        long total = 0;
        while (total <= expected.Value)
        {
            var read = await c.Content.ReadAsync(window.AsMemory(0, (int)Math.Min(window.Length, expected.Value + 1 - total)), ct);
            if (read <= 0) break;
            await buffer.WriteAsync(window.AsMemory(0, read), ct);
            total += read;
        }

        var received = upload.Value.Receive(c.Index, total);
        if (received.IsFailure) return Result<MediaUploadDto>.Fail(received.Error);

        buffer.Position = 0;
        await _staging.SavePart(c.UploadId, c.Index, buffer, ct);
        await _uow.SaveChangesAsync(ct);

        return Result<MediaUploadDto>.Ok(UploadAccess.ToDto(upload.Value));
    }
}

/// <summary>
/// Every part is in: the whole goes through the same door a single upload does, so the type is
/// read from the bytes, a video knows its running time, and an image needs its alt text.
/// </summary>
public sealed record CompleteMediaUploadCommand(Guid ActorId, Guid UploadId, string? AltText) : ICommand<MediaAssetDto>;

public sealed class CompleteMediaUploadHandler : ICommandHandler<CompleteMediaUploadCommand, MediaAssetDto>
{
    private readonly IMediaUploadRepository _uploads;
    private readonly IUploadStaging _staging;
    private readonly ICommandHandler<UploadMediaAssetCommand, MediaAssetDto> _upload;
    private readonly IUnitOfWork _uow;

    public CompleteMediaUploadHandler(
        IMediaUploadRepository uploads, IUploadStaging staging,
        ICommandHandler<UploadMediaAssetCommand, MediaAssetDto> upload, IUnitOfWork uow)
    {
        _uploads = uploads;
        _staging = staging;
        _upload = upload;
        _uow = uow;
    }

    public async Task<Result<MediaAssetDto>> Handle(CompleteMediaUploadCommand c, CancellationToken ct)
    {
        var upload = await UploadAccess.ForOwner(_uploads, c.UploadId, c.ActorId, ct);
        if (upload.IsFailure) return Result<MediaAssetDto>.Fail(upload.Error);

        var whole = upload.Value.Complete();
        if (whole.IsFailure) return Result<MediaAssetDto>.Fail(whole.Error);

        Result<MediaAssetDto> stored;
        await using (var assembled = await _staging.Assemble(c.UploadId, upload.Value.PartCount, ct))
            stored = await _upload.Handle(new UploadMediaAssetCommand(c.ActorId, assembled, upload.Value.FileName, c.AltText), ct);

        // A refusal (an image without alt text, a video whose running time the file does not
        // give) keeps the parts: the owner fixes the one thing and completes again.
        if (stored.IsFailure) return stored;

        _uploads.Remove(upload.Value);
        await _uow.SaveChangesAsync(ct);
        await _staging.Discard(c.UploadId, ct);

        return stored;
    }
}

public sealed record AbandonMediaUploadCommand(Guid ActorId, Guid UploadId) : ICommand<bool>;

public sealed class AbandonMediaUploadHandler : ICommandHandler<AbandonMediaUploadCommand, bool>
{
    private readonly IMediaUploadRepository _uploads;
    private readonly IUploadStaging _staging;
    private readonly IUnitOfWork _uow;

    public AbandonMediaUploadHandler(IMediaUploadRepository uploads, IUploadStaging staging, IUnitOfWork uow)
    {
        _uploads = uploads;
        _staging = staging;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(AbandonMediaUploadCommand c, CancellationToken ct)
    {
        var upload = await UploadAccess.ForOwner(_uploads, c.UploadId, c.ActorId, ct);
        if (upload.IsFailure) return Result<bool>.Fail(upload.Error);

        _uploads.Remove(upload.Value);
        await _uow.SaveChangesAsync(ct);
        await _staging.Discard(c.UploadId, ct);
        return Result<bool>.Ok(true);
    }
}

internal static class UploadAccess
{
    /// <summary>Someone else's upload is not found rather than forbidden: an id is not guessable, and confirming one is a leak.</summary>
    public static async Task<Result<MediaUpload>> ForOwner(IMediaUploadRepository uploads, Guid uploadId, Guid actorId, CancellationToken ct)
    {
        var upload = await uploads.GetById(new MediaUploadId(uploadId), ct);
        if (upload is null || upload.OwnerId.Value != actorId)
            return Result<MediaUpload>.Fail(new Error("upload.not_found", "No such upload; begin it again."));
        return Result<MediaUpload>.Ok(upload);
    }

    public static MediaUploadDto ToDto(MediaUpload u) =>
        new(u.Id.Value, u.FileName, u.TotalBytes, u.PartBytes, u.PartCount, u.Received.OrderBy(i => i).ToList(), u.StartedAt);
}
