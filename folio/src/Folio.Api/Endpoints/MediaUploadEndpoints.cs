using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Media;

namespace Folio.Api.Endpoints;

/// <summary>
/// A file in parts. One request carries 25 MB at most; a film's master is ten times that. The
/// owner begins an upload, sends each part as a raw body, reads the receipt to resume, and
/// completes it - which runs the single upload's own path over the assembled bytes.
/// </summary>
public static class MediaUploadEndpoints
{
    public static IEndpointRouteBuilder MapMediaUploadEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/media/uploads").WithTags("Media").WithFolioProblems();

        group.MapPost("/", async (BeginMediaUploadRequest r, ICurrentUser user,
            ICommandHandler<BeginMediaUploadCommand, MediaUploadDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new BeginMediaUploadCommand(actor, r.FileName, r.TotalBytes, r.PartBytes), ct);
            return ApiResults.Created(result, dto => $"/api/v1/media/uploads/{dto.Id}");
        })
            .WithName("BeginMediaUpload")
            .Produces<MediaUploadDto>(StatusCodes.Status201Created)
            .WithSummary("Begins a chunked upload (up to 200 MB). Answers the part size and count; send each part to /parts/{index}.");

        group.MapGet("/{uploadId:guid}", (Guid uploadId, ICurrentUser user,
                IQueryHandler<GetMediaUploadQuery, MediaUploadDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetMediaUploadQuery(actor, uploadId), ct)))
            .WithName("GetMediaUpload")
            .Produces<MediaUploadDto>(StatusCodes.Status200OK)
            .WithSummary("The receipt: which parts have arrived, so a dropped connection resumes where it stopped.");

        group.MapPut("/{uploadId:guid}/parts/{index:int}", async (Guid uploadId, int index, Stream body, ICurrentUser user,
            ICommandHandler<ReceiveMediaUploadPartCommand, MediaUploadDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Ok(await h.Handle(new ReceiveMediaUploadPartCommand(actor, uploadId, index, body), ct));
        })
            .WithName("ReceiveMediaUploadPart")
            .Produces<MediaUploadDto>(StatusCodes.Status200OK)
            .WithSummary("One part as the raw body, exactly as long as the receipt says for that index. A part sent twice counts once.")
            .RequireRateLimiting(RateLimitPolicies.Upload);

        group.MapPost("/{uploadId:guid}/complete", async (Guid uploadId, CompleteMediaUploadRequest r, ICurrentUser user,
            ICommandHandler<CompleteMediaUploadCommand, MediaAssetDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new CompleteMediaUploadCommand(actor, uploadId, r.AltText), ct);
            return ApiResults.Created(result, dto => $"/api/v1/media/{dto.Id}");
        })
            .WithName("CompleteMediaUpload")
            .Produces<MediaAssetDto>(StatusCodes.Status201Created)
            .WithSummary("Assembles the parts and stores the file as one upload would: type from the bytes, a video's running time read, an image needing alt text. A refusal keeps the parts.")
            .RequireRateLimiting(RateLimitPolicies.Upload);

        group.MapDelete("/{uploadId:guid}", (Guid uploadId, ICurrentUser user,
                ICommandHandler<AbandonMediaUploadCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new AbandonMediaUploadCommand(actor, uploadId), ct)))
            .WithName("AbandonMediaUpload")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Discards the parts. Uploads nobody completes are discarded after a day anyway.");

        return app;
    }
}
