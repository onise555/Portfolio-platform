using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class MediaUploadTests
{
    public static void Run()
    {
        Check.Section("Media uploads / a file in parts");

        var owner = UserId.New();
        var now = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

        Check.Fails(MediaUpload.Begin(owner, " ", 1_000, null, now), "upload.file_name", "an upload needs a file name");
        Check.Fails(MediaUpload.Begin(owner, "master.mp4", 0, null, now), "upload.empty", "and at least one byte");
        Check.Fails(MediaUpload.Begin(owner, "master.mp4", MediaUpload.MaxBytes + 1, null, now), "upload.too_large", "and at most 200 MB");
        Check.Fails(MediaUpload.Begin(owner, "master.mp4", 1_000, 1024, now), "upload.part_size", "a part under 256 KB is refused");
        Check.Fails(MediaUpload.Begin(owner, "master.mp4", 1_000, MediaUpload.MaxPartBytes + 1, now), "upload.part_size", "and one over 8 MB");

        var upload = MediaUpload.Begin(owner, "master.mp4", 1_000_000, 300_000, now).Value;
        Check.True(upload.PartCount == 4 && upload.PartBytes == 300_000 && upload.FileName == "master.mp4" && !upload.IsComplete,
            "a megabyte in 300 KB parts is four parts, the last one short");
        Check.True(upload.ExpectedLength(0).Value == 300_000 && upload.ExpectedLength(3).Value == 100_000,
            "and each part knows how long it must be");
        Check.Fails(upload.ExpectedLength(4), "upload.part_index", "a part past the last is refused");
        Check.Fails(upload.Receive(0, 299_999), "upload.part_length", "a short part is refused");
        Check.Fails(upload.Receive(3, 300_000), "upload.part_length", "and a long last part");
        Check.Fails(upload.Complete(), "upload.incomplete", "nothing has arrived, so nothing assembles");

        Check.Ok(upload.Receive(2, 300_000), "parts arrive in any order");
        Check.Ok(upload.Receive(2, 300_000), "a part sent twice");
        Check.True(upload.Received.Count == 1, "counts once");
        Check.Ok(upload.Receive(0, 300_000), "part 0");
        Check.Ok(upload.Receive(1, 300_000), "part 1");
        Check.Fails(upload.Complete(), "upload.incomplete", "three of four is not whole");
        Check.Ok(upload.Receive(3, 100_000), "the short last part");
        Check.True(upload.IsComplete, "every part is in");
        Check.Ok(upload.Complete(), "and the whole can be assembled");

        var eightMb = MediaUpload.Begin(owner, "a.mp4", 200L * 1024 * 1024, null, now).Value;
        Check.True(eightMb.PartBytes == MediaUpload.MaxPartBytes && eightMb.PartCount == 25, "the default part is 8 MB: 200 MB is 25 parts");
    }
}
