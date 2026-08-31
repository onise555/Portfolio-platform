using Folio.Api.Common;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Media;
using Microsoft.AspNetCore.Mvc;

namespace Folio.Api.Endpoints;

public static class MediaEndpoints
{
    public static IEndpointRouteBuilder MapMediaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/media").WithTags("Media").WithFolioProblems();

        group.MapGet("/", (string? kind, int? page, int? size, ICurrentUser user,
                IQueryHandler<ListMediaAssetsQuery, Page<MediaAssetDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListMediaAssetsQuery(actor, kind, page, size), ct)))
            .WithName("ListMediaAssets")
            .WithSummary("Owner-only: enumerating the library would expose unpublished covers.");

        group.MapGet("/{mediaId:guid}", (Guid mediaId,
                IQueryHandler<GetMediaAssetQuery, MediaAssetDto> h, CancellationToken ct) =>
                h.Ask(new GetMediaAssetQuery(mediaId), ct))
            .WithName("GetMediaAsset")
            .WithSummary("Public by id: a published page needs it, and an id is not guessable.");

        group.MapPost("/", async (CreateMediaRequest r, ICurrentUser user,
            ICommandHandler<CreateMediaAssetCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(
                new CreateMediaAssetCommand(actor, r.Kind, r.StorageKey, r.AltText, r.Width, r.Height,
                r.DurationMs, r.FocalX, r.FocalY, r.Placeholder, r.Bytes, r.ContentType), ct);
            return ApiResults.Created(result, id => $"/api/media/{id}");
        })
            .WithName("CreateMediaAsset")
            .WithSummary("Registers an already-uploaded object. Images without alt text are rejected.");

        group.MapPut("/{mediaId:guid}", (Guid mediaId, UpdateMediaAssetRequest r, ICurrentUser user,
                ICommandHandler<UpdateMediaAssetCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new UpdateMediaAssetCommand(actor, mediaId, r.AltText, r.Width, r.Height), ct)))
            .WithName("UpdateMediaAsset");

        group.MapPut("/{mediaId:guid}/framing", (Guid mediaId, MediaFramingRequest r, ICurrentUser user,
                ICommandHandler<SetMediaFramingCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SetMediaFramingCommand(actor, mediaId, r.FocalX, r.FocalY, r.Placeholder), ct)))
            .WithName("SetMediaFraming")
            .WithSummary("Editorial: where the subject is, so three aspect ratios keep it.");

        group.MapPut("/{mediaId:guid}/rendition", (Guid mediaId, MediaRenditionRequest r, ICurrentUser user,
                ICommandHandler<SetMediaRenditionCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SetMediaRenditionCommand(actor, mediaId, r.Bytes, r.ContentType, r.DurationMs, r.Variants), ct)))
            .WithName("SetMediaRendition")
            .WithSummary("Machine-produced: what the uploader measured and the resizer emitted.");

        group.MapPost("/upload", async (IFormFile file, [FromForm] string? altText, ICurrentUser user,
            ICommandHandler<UploadMediaAssetCommand, MediaAssetDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            await using var stream = file.OpenReadStream();
            var result = await h.Handle(new UploadMediaAssetCommand(actor, stream, file.FileName, altText), ct);
            return ApiResults.Created(result, dto => $"/api/media/{dto.Id}");
        })
            .WithName("UploadMediaAsset")
            .WithSummary("The type is read from the file's own bytes, never from its name or extension.")
            // Cross-site posts are already blocked by the auth cookie's SameSite=Strict policy;
            // a token is the next layer, not the only one.
            .DisableAntiforgery();

        group.MapDelete("/{mediaId:guid}", (Guid mediaId, ICurrentUser user,
                ICommandHandler<DeleteMediaAssetCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteMediaAssetCommand(actor, mediaId), ct)))
            .WithName("DeleteMediaAsset");

        return app;
    }
}
