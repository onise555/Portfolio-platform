using Folio.Api.Common;
using Folio.Api.Infrastructure;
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
        var group = app.MapGroup("/api/v1/media").WithTags("Media").WithFolioProblems();

        group.MapGet("/", (string? kind, int? page, int? size, string? q, ICurrentUser user,
                IQueryHandler<ListMediaAssetsQuery, Page<MediaAssetDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListMediaAssetsQuery(actor, kind, page, size, q), ct)))
            .WithName("ListMediaAssets")
            .Produces<Page<MediaAssetDto>>(StatusCodes.Status200OK)
            .WithSummary("Owner-only: enumerating the library would expose unpublished covers.");

        // The counts on the library's filter chips and its line of room, over the whole library.
        group.MapGet("/summary", (ICurrentUser user,
                IQueryHandler<GetMediaSummaryQuery, MediaSummaryDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetMediaSummaryQuery(actor), ct)))
            .WithName("GetMediaSummary")
            .Produces<MediaSummaryDto>(StatusCodes.Status200OK)
            .WithSummary("The library at a glance: files, images, videos, models, unused, bytes, and the limit "
                         + "the site sets (null when none). A collaborator reads the owner's library.");

        // The places behind a refused delete's count, so the owner can go and change them.
        group.MapGet("/{mediaId:guid}/usages", (Guid mediaId, ICurrentUser user,
                IQueryHandler<ListMediaUsagesQuery, IReadOnlyList<UsageDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListMediaUsagesQuery(actor, mediaId), ct)))
            .WithName("ListMediaUsages")
            .Produces<IReadOnlyList<UsageDto>>(StatusCodes.Status200OK)
            .WithSummary("Where the asset is used: [{kind, id, title, field}], the bin included. Empty means "
                         + "nothing holds it and it can be deleted.");

        group.MapGet("/{mediaId:guid}", (Guid mediaId, ICurrentUser user,
                IQueryHandler<GetMediaAssetQuery, MediaAssetDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetMediaAssetQuery(actor, mediaId), ct)))
            .WithName("GetMediaAsset")
            .Produces<MediaAssetDto>(StatusCodes.Status200OK)
            .WithSummary("Owner-only, like the rest of this group. The summary here used to say "
                         + "public-by-id, which the group's own RequireAuthorization contradicted: "
                         + "a published page assembles URLs from the storage key and never calls "
                         + "this, so nothing anonymous ever needed it.");

        group.MapPost("/", async (CreateMediaRequest r, ICurrentUser user,
            ICommandHandler<CreateMediaAssetCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(
                new CreateMediaAssetCommand(actor, r.Kind, r.StorageKey, r.AltText, r.Width, r.Height,
                r.DurationMs, r.FocalX, r.FocalY, r.Placeholder, r.Bytes, r.ContentType), ct);
            return ApiResults.Created(result, id => $"/api/v1/media/{id}");
        })
            .WithName("CreateMediaAsset")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("Registers an already-uploaded object. Images without alt text are rejected.");

        group.MapPut("/{mediaId:guid}", (Guid mediaId, UpdateMediaAssetRequest r, ICurrentUser user,
                ICommandHandler<UpdateMediaAssetCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new UpdateMediaAssetCommand(actor, mediaId, r.AltText, r.Width, r.Height), ct)))
            .WithName("UpdateMediaAsset")
            .Produces(StatusCodes.Status204NoContent);

        // ARCHITECTURE 14. A draft, not a value: the owner reads it, edits it, and sends it back
        // through the ordinary update. The invariant exists so a screen reader is told something
        // useful, and filling the field in automatically would satisfy it and defeat it at once.
        group.MapGet("/{mediaId:guid}/alt-text/suggestion", (Guid mediaId, ICurrentUser user,
                IQueryHandler<SuggestAltTextQuery, AltTextSuggestion> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new SuggestAltTextQuery(actor, mediaId), ct)))
            .WithName("SuggestAltText")
            .Produces<AltTextSuggestion>(StatusCodes.Status200OK)
            .WithSummary("A proposed sentence for the owner to correct. Empty when no model is "
                         + "configured, which is not an error.");

        group.MapPut("/{mediaId:guid}/framing", (Guid mediaId, MediaFramingRequest r, ICurrentUser user,
                ICommandHandler<SetMediaFramingCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SetMediaFramingCommand(actor, mediaId, r.FocalX, r.FocalY, r.Placeholder), ct)))
            .WithName("SetMediaFraming")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Editorial: where the subject is, so three aspect ratios keep it.");

        group.MapPut("/{mediaId:guid}/library", (Guid mediaId, MediaLibraryDetailsRequest r,
                ICurrentUser user,
                ICommandHandler<SetMediaLibraryDetailsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetMediaLibraryDetailsCommand(
                actor, mediaId, r.Title, r.OriginalFileName, r.Checksum,
                r.License, r.Attribution), ct)))
            .WithName("SetMediaLibraryDetails")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Filing, not rendering: what the owner calls it, what it arrived as, and "
                         + "what licence it carries.");

        group.MapPut("/{mediaId:guid}/rendition", (Guid mediaId, MediaRenditionRequest r, ICurrentUser user,
                ICommandHandler<SetMediaRenditionCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new SetMediaRenditionCommand(actor, mediaId, r.Bytes, r.ContentType, r.DurationMs, r.Variants), ct)))
            .WithName("SetMediaRendition")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Machine-produced: what the uploader measured and the resizer emitted.");

        group.MapPut("/{mediaId:guid}/poster", (Guid mediaId, MediaPosterRequest r, ICurrentUser user,
                ICommandHandler<SetMediaPosterCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new SetMediaPosterCommand(actor, mediaId, r.PosterId), ct)))
            .WithName("SetMediaPoster")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("The still shown before a video plays: an image from the library, or null to clear it.");

        group.MapPost("/{mediaId:guid}/captions", async (Guid mediaId, IFormFile file, [FromForm] string language,
            [FromForm] string? label, ICurrentUser user,
            ICommandHandler<AddMediaCaptionsCommand, MediaAssetDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            await using var stream = file.OpenReadStream();
            return ApiResults.Ok(await h.Handle(new AddMediaCaptionsCommand(actor, mediaId, stream, language, label), ct));
        })
            .WithName("AddMediaCaptions")
            .Produces<MediaAssetDto>(StatusCodes.Status200OK)
            .WithSummary("Multipart 'file' (WebVTT), 'language' (a tag such as ka or en) and an optional 'label'. "
                         + "One track per language; the same language again replaces.")
            .DisableAntiforgery();

        group.MapDelete("/{mediaId:guid}/captions/{language}", (Guid mediaId, string language, ICurrentUser user,
                ICommandHandler<RemoveMediaCaptionsCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RemoveMediaCaptionsCommand(actor, mediaId, language), ct)))
            .WithName("RemoveMediaCaptions")
            .Produces(StatusCodes.Status204NoContent);

        group.MapPost("/upload", async (IFormFile file, [FromForm] string? altText, ICurrentUser user,
            ICommandHandler<UploadMediaAssetCommand, MediaAssetDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            await using var stream = file.OpenReadStream();
            var result = await h.Handle(new UploadMediaAssetCommand(actor, stream, file.FileName, altText), ct);
            return ApiResults.Created(result, dto => $"/api/v1/media/{dto.Id}");
        })
            .WithName("UploadMediaAsset")
            .Produces<MediaAssetDto>(StatusCodes.Status201Created)
            .WithSummary("The type is read from the file's own bytes, never from its name or extension.")
            // Cross-site posts are already blocked by the auth cookie's SameSite=Strict policy;
            // a token is the next layer, not the only one.
            .DisableAntiforgery()
            // SPEC 7.3: a concurrency limit, because the cost of an upload is how many images are
            // being decoded at once, not how often one arrives.
            .RequireRateLimiting(RateLimitPolicies.Upload);

        // A new file behind the same asset. Everything that points at the asset keeps pointing at
        // it; the address of the file changes, which is what busts every cache of the old one.
        group.MapPut("/{mediaId:guid}/file", async (Guid mediaId, IFormFile file, ICurrentUser user,
            ICommandHandler<ReplaceMediaFileCommand, MediaAssetDto> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;

            await using var stream = file.OpenReadStream();
            return ApiResults.Ok(await h.Handle(new ReplaceMediaFileCommand(actor, mediaId, stream, file.FileName), ct));
        })
            .WithName("ReplaceMediaFile")
            .Produces<MediaAssetDto>(StatusCodes.Status200OK)
            .WithSummary("Multipart 'file'. Keeps the id, alt text and usages; the bytes, size, type and "
                         + "renditions are the new file's. Same kind only.")
            .DisableAntiforgery()
            .RequireRateLimiting(RateLimitPolicies.Upload);

        group.MapDelete("/{mediaId:guid}", (Guid mediaId, ICurrentUser user,
                ICommandHandler<DeleteMediaAssetCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteMediaAssetCommand(actor, mediaId), ct)))
            .WithName("DeleteMediaAsset")
            .Produces(StatusCodes.Status204NoContent);

        return app;
    }
}
