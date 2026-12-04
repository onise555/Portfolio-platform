using Folio.Application.Media;
using Folio.Domain.Common;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>A file arriving in parts: begun, received in any order, resumed, completed through the single upload's own door, or abandoned.</summary>
public static class MediaUploadUseCaseTests
{
    public static async Task Run()
    {
        Check.Section("Media uploads / a file in parts, assembled through the single upload's door");

        var w = new TestWorld();
        var owner = Some.User().WithEmail("upload-owner@example.com").Build();
        var stranger = Some.User().WithEmail("upload-stranger@example.com").Build();
        w.Users.Items[owner.Id] = owner;
        w.Users.Items[stranger.Id] = stranger;

        var begin = new BeginMediaUploadHandler(w.Uploads, w.Users, w.Uow, w.Clock);
        Check.Fails(await begin.Handle(new BeginMediaUploadCommand(Guid.NewGuid(), "a.png", 1_000_000, null), default),
            "user.forbidden", "an unknown actor cannot begin an upload");
        Check.Fails(await begin.Handle(new BeginMediaUploadCommand(owner.Id.Value, "a.png", 0, null), default),
            "upload.empty", "an empty file is refused before anything is written");

        var size = 700_000;
        var begun = await begin.Handle(new BeginMediaUploadCommand(owner.Id.Value, "cover.png", size, 300_000), default);
        Check.True(begun.IsSuccess && begun.Value.PartCount == 3 && begun.Value.PartBytes == 300_000 && begun.Value.Received.Count == 0,
            $"an upload begins with its receipt ({(begun.IsFailure ? begun.Error.Code : "ok")})");
        var id = begun.Value.Id;

        // Bytes that differ from each other and from one run to the next not at all: a pattern,
        // not a generator, since nothing here is about chance.
        var bytes = Enumerable.Range(0, size).Select(i => (byte)(i * 31 + 7)).ToArray();
        bytes[0] = 0x89; bytes[1] = 0x50; bytes[2] = 0x4E; bytes[3] = 0x47;

        var receive = new ReceiveMediaUploadPartHandler(w.Uploads, w.Staging, w.Uow);
        Check.Fails(await receive.Handle(new ReceiveMediaUploadPartCommand(stranger.Id.Value, id, 0, new MemoryStream(bytes, 0, 300_000)), default),
            "upload.not_found", "somebody else's upload is not found");
        Check.Fails(await receive.Handle(new ReceiveMediaUploadPartCommand(owner.Id.Value, id, 3, new MemoryStream(bytes, 0, 100_000)), default),
            "upload.part_index", "a part past the last is refused");
        Check.Fails(await receive.Handle(new ReceiveMediaUploadPartCommand(owner.Id.Value, id, 0, new MemoryStream(bytes, 0, 299_000)), default),
            "upload.part_length", "a short part is refused and not kept");
        Check.True(w.Staging.Parts.Count == 0, "nothing was staged for it");

        var second = await receive.Handle(new ReceiveMediaUploadPartCommand(owner.Id.Value, id, 2, new MemoryStream(bytes, 600_000, 100_000)), default);
        Check.True(second.IsSuccess && second.Value.Received is [2], "the last part may arrive first");
        Check.Ok(await receive.Handle(new ReceiveMediaUploadPartCommand(owner.Id.Value, id, 0, new MemoryStream(bytes, 0, 300_000)), default), "part 0");

        var complete = new CompleteMediaUploadHandler(w.Uploads, w.Staging,
            new UploadMediaAssetHandler(w.Storage, w.Media, w.Users, w.Uow), w.Uow);
        Check.Fails(await complete.Handle(new CompleteMediaUploadCommand(owner.Id.Value, id, "A cover"), default),
            "upload.incomplete", "two of three parts is not whole");

        var status = await new GetMediaUploadHandler(w.Uploads).Handle(new GetMediaUploadQuery(owner.Id.Value, id), default);
        Check.True(status.IsSuccess && status.Value.Received is [0, 2], "the receipt says which parts to send again");
        Check.Ok(await receive.Handle(new ReceiveMediaUploadPartCommand(owner.Id.Value, id, 1, new MemoryStream(bytes, 300_000, 300_000)), default), "part 1");
        Check.Ok(await receive.Handle(new ReceiveMediaUploadPartCommand(owner.Id.Value, id, 1, new MemoryStream(bytes, 300_000, 300_000)), default), "part 1 again, after a retry");

        Check.Fails(await complete.Handle(new CompleteMediaUploadCommand(owner.Id.Value, id, null), default),
            "media.alt_required", "the assembled image needs its alt text, like any upload");
        Check.True(w.Uploads.Items.ContainsKey(new MediaUploadId(id)) && w.Staging.Parts.Count == 3, "and a refusal keeps the parts");

        var done = await complete.Handle(new CompleteMediaUploadCommand(owner.Id.Value, id, "A cover"), default);
        Check.True(done.IsSuccess && done.Value.Kind == "Image" && done.Value.AltText == "A cover",
            $"the whole is stored as one upload would be ({(done.IsFailure ? done.Error.Code : "ok")})");
        var stored = w.Storage.Files.Values.Single();
        Check.True(stored.Length == size && stored.AsSpan().SequenceEqual(bytes), "and the bytes are the parts in order");
        Check.True(!w.Uploads.Items.ContainsKey(new MediaUploadId(id)) && w.Staging.Discarded.Contains(id), "the receipt and the parts are gone");

        var other = await begin.Handle(new BeginMediaUploadCommand(owner.Id.Value, "b.mp4", 1_000_000, null), default);
        var abandon = new AbandonMediaUploadHandler(w.Uploads, w.Staging, w.Uow);
        Check.Fails(await abandon.Handle(new AbandonMediaUploadCommand(stranger.Id.Value, other.Value.Id), default), "upload.not_found", "only the owner abandons");
        Check.Ok(await abandon.Handle(new AbandonMediaUploadCommand(owner.Id.Value, other.Value.Id), default), "an upload is abandoned");
        Check.True(w.Staging.Discarded.Contains(other.Value.Id) && !w.Uploads.Items.ContainsKey(new MediaUploadId(other.Value.Id)), "with its parts");
    }
}
