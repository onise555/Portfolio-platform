using Folio.Application.Abstractions;

namespace Folio.Api.Endpoints;

public static class MediaFileEndpoints
{
    /// <summary>
    /// Serves stored bytes. Deliberately an endpoint rather than static files: the storage key is
    /// resolved through the port, so moving to object storage later changes one class and no URL.
    /// </summary>
    public static IEndpointRouteBuilder MapMediaFiles(this IEndpointRouteBuilder app)
    {
        app.MapGet("/media/{**storageKey}", async (
            string storageKey, IMediaStorage storage, HttpContext http, CancellationToken ct) =>
        {
            var content = await storage.Open(storageKey, ct);
            if (content is null) return Results.NotFound();

            // Uploaded files are immutable — the key changes when the bytes do.
            http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";

            var contentType = Path.GetExtension(storageKey).ToLowerInvariant() switch
            {
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                ".mp4" => "video/mp4",
                ".mov" => "video/quicktime",
                ".webm" => "video/webm",
                ".glb" => "model/gltf-binary",
                ".vtt" => "text/vtt",
                _ => "application/octet-stream"
            };

            // ARCHITECTURE 10 asks for this: anything that is not a picture or a video is handed
            // over as a download rather than rendered. Upload already refuses everything but the
            // five accepted formats, and nosniff already stops a browser guessing - this is the
            // third layer, and the one that still holds if a future storage backend serves a key
            // this endpoint did not write.
            if (contentType == "application/octet-stream")
                http.Response.Headers.ContentDisposition = "attachment";

            return Results.Stream(content, contentType, enableRangeProcessing: true);
        })
            .WithTags("Media")
            .WithName("GetMediaFile")
            // Whatever was uploaded, byte for byte; the type is the stored asset's own.
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .ExcludeFromDescription();

        return app;
    }
}
