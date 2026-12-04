using Folio.Application.Abstractions;
using Folio.Application.Media;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// The library at a glance - its counts and its room - and the room held: whoever runs the site
/// may set what a library holds, and every way a file comes in is refused past it, so the line
/// the owner reads ("2.1 GB of 10 GB") is the rule the server keeps. Uploads keep the name the
/// file came with, which is what the library calls a tile.
/// </summary>
public static class MediaSummaryUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();
        // An administrator, because registering a stored file is theirs (it names any file on the
        // disk); the library and its limit are the same for every account.
        var owner = Some.User().WithEmail("library-owner@example.com").AsRole(Domain.Users.UserRole.Administrator).Build();
        w.Users.Items[owner.Id] = owner;

        Check.Section("Media / the library at a glance");

        var upload = new UploadMediaAssetHandler(w.Storage, w.Media, w.Users, w.Uow);
        var poster = await upload.Handle(new UploadMediaAssetCommand(owner.Id.Value, new MemoryStream(new byte[300]),
            @"C:\fakepath\signal-loss-poster.png", "A radio mast at dusk"), default);
        Check.True(poster.IsSuccess && poster.Value.OriginalFileName == "signal-loss-poster.png",
            "an upload keeps the name it came with, without the browser's path");
        var still = await upload.Handle(new UploadMediaAssetCommand(owner.Id.Value, new MemoryStream(new byte[200]),
            "harbour-cover.png", "A harbour at night"), default);

        var film = MediaAsset.Create(owner.Id, MediaKind.Video, "films/harbour.mp4", null, 1280, 720,
            durationMs: 6_000, bytes: 500, contentType: "video/mp4").Value;
        w.Media.Add(film);
        w.Guard.Usages[(ReferencedResource.Media, poster.Value.Id)] = 3;

        var summary = new GetMediaSummaryHandler(w.Media, w.Users, w.Guard);
        Check.Fails(await summary.Handle(new GetMediaSummaryQuery(Guid.NewGuid()), default),
            "user.forbidden", "nobody unknown reads a library");
        var glance = await summary.Handle(new GetMediaSummaryQuery(owner.Id.Value), default);
        Check.True(glance.IsSuccess && glance.Value is { Files: 3, Images: 2, Videos: 1, Models: 0, Unused: 2, Bytes: 1000, LimitBytes: null },
            "every file, each kind, the two nothing uses and what they weigh - and no limit when the site sets none");

        var came = new DateTimeOffset(2026, 9, 28, 10, 0, 0, TimeSpan.Zero);
        w.Media.Uploaded[new MediaId(poster.Value.Id)] = came;
        var one = await new GetMediaAssetHandler(w.Media, w.Guard).Handle(new GetMediaAssetQuery(owner.Id.Value, poster.Value.Id), default);
        Check.True(one.IsSuccess && one.Value.UploadedAt == came, "a file says when it came into the library");
        var listed = await new ListMediaAssetsHandler(w.Media, w.Users, w.Guard).Handle(new ListMediaAssetsQuery(owner.Id.Value, null, 1, 50), default);
        Check.True(listed.Value.Items.Single(m => m.Id == poster.Value.Id).UploadedAt == came
                   && listed.Value.Items.Single(m => m.Id == still.Value.Id).UploadedAt is null,
            "and so does the library's list, for each file it knows the date of");

        Check.Section("Media / a library holds what the site lets it");

        var limit = new MediaLibraryLimit(1_200);
        var limited = await new GetMediaSummaryHandler(w.Media, w.Users, w.Guard, limit: limit)
            .Handle(new GetMediaSummaryQuery(owner.Id.Value), default);
        Check.True(limited.Value.LimitBytes == 1_200, "the summary says what the library may hold");

        var held = new UploadMediaAssetHandler(w.Storage, w.Media, w.Users, w.Uow, limit: limit);
        var files = w.Storage.Files.Count;
        Check.Fails(await held.Handle(new UploadMediaAssetCommand(owner.Id.Value, new MemoryStream(new byte[201]), "too-much.png", "One byte too many"), default),
            "media.library_full", "a file past the room is refused");
        Check.True(w.Storage.Files.Count == files, "and its bytes are not left behind");
        Check.Ok(await held.Handle(new UploadMediaAssetCommand(owner.Id.Value, new MemoryStream(new byte[200]), "just-fits.png", "Exactly the room left"), default),
            "a file that exactly fills the room goes in");

        var begin = new BeginMediaUploadHandler(w.Uploads, w.Users, w.Uow, w.Clock, w.Media, limit: limit);
        Check.Fails(await begin.Handle(new BeginMediaUploadCommand(owner.Id.Value, "a-film.mp4", 50_000_000, null), default),
            "media.library_full", "a file in parts is refused before the first part, from the size it says it has");

        var replace = new ReplaceMediaFileHandler(w.Storage, w.Media, w.Uow, limit);
        Check.Fails(await replace.Handle(new ReplaceMediaFileCommand(owner.Id.Value, still.Value.Id, new MemoryStream(new byte[201]), "harbour-cover-v2.png"), default),
            "media.library_full", "a replacement needs room only for what it adds - one byte more than the old file is too much in a full library");
        var swapped = await replace.Handle(new ReplaceMediaFileCommand(owner.Id.Value, still.Value.Id, new MemoryStream(new byte[150]), "harbour-cover-v2.png"), default);
        Check.True(swapped.IsSuccess && swapped.Value.OriginalFileName == "harbour-cover-v2.png",
            "a smaller one goes in, under its own name");

        var register = new CreateMediaAssetHandler(w.Media, w.Users, w.Uow, limit);
        Check.Fails(await register.Handle(new CreateMediaAssetCommand(owner.Id.Value, "Image", "covers/elsewhere.png", "Registered", 800, 600,
            null, null, null, null, 51, "image/png"), default),
            "media.library_full", "and so is a file registered from elsewhere");
    }
}
