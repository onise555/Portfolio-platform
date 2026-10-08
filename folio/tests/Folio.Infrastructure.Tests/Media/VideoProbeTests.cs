using Folio.Infrastructure.Media;
using Folio.TestKit;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// A video's running time and frame size, read from its own container - the reason no video
/// could be uploaded was that nothing ever read them, and the domain will not keep a video that
/// does not know how long it runs.
/// </summary>
public static class VideoProbeTests
{
    public static async Task Run()
    {
        Check.Section("Media / a video says how long it runs, in its own bytes");

        var mp4 = VideoProbe.Read(VideoFixtures.Mp4(12_500, 1920, 1080), ".mp4");
        Check.True(mp4 is { DurationMs: 12_500, Width: 1920, Height: 1080 },
            $"an MP4's mvhd gives the running time and its video track's tkhd the frame, past an audio track ({mp4})");

        var wide = VideoProbe.Read(VideoFixtures.Mp4(3_600_000, 3840, 2160, version1: true), ".mp4");
        Check.True(wide is { DurationMs: 3_600_000, Width: 3840 }, $"a version-1 header with 64-bit times reads the same ({wide})");

        var mov = VideoProbe.Read(VideoFixtures.Mp4(4_000, 1280, 720, quickTime: true), ".mov");
        Check.True(mov is { DurationMs: 4_000, Height: 720 }, $"a QuickTime file is the same boxes ({mov})");

        var webm = VideoProbe.Read(VideoFixtures.WebM(7_250, 640, 360), ".webm");
        Check.True(webm is { DurationMs: 7_250, Width: 640, Height: 360 },
            $"a WebM's Info/Duration in TimecodeScale units, and its track's pixel size ({webm})");

        Check.True(VideoProbe.Read(VideoFixtures.WebM(7_250, 640, 360, docType: "matroska"), ".webm") is null,
            "a Matroska file sharing WebM's magic is not read as WebM");
        Check.True(VideoProbe.Read(VideoFixtures.Mp4(1_000, 10, 10, withMoov: false), ".mp4") is { DurationMs: null } or null,
            "an MP4 with no movie header says nothing rather than guessing");
        Check.True(VideoProbe.Read(new byte[] { 0, 0, 0, 255, 0x66, 0x74, 0x79, 0x70 }, ".mp4") is null or { DurationMs: null },
            "and a box that claims more bytes than the file has is not followed off the end");

        Check.Section("Media / storage records what the video said");

        var root = Path.Combine(Path.GetTempPath(), $"folio-video-{Guid.NewGuid():N}");
        try
        {
            var storage = new LocalMediaStorage(Options.Create(new MediaStorageOptions { Root = root }));

            using (var clip = new MemoryStream(VideoFixtures.Mp4(9_000, 1080, 1920)))
            {
                var stored = await storage.Save(clip, "reel.mp4", default);
                Check.True(stored.IsSuccess && stored.Value is { ContentType: "video/mp4", DurationMs: 9_000, Width: 1080, Height: 1920 }
                           && stored.Value.StorageKey.EndsWith(".mp4", StringComparison.Ordinal),
                    "an MP4 is stored with its running time and its portrait frame");
            }

            using (var quicktime = new MemoryStream(VideoFixtures.Mp4(2_000, 640, 480, quickTime: true)))
            {
                var stored = await storage.Save(quicktime, "take.mov", default);
                Check.True(stored.IsSuccess && stored.Value is { ContentType: "video/quicktime", DurationMs: 2_000 }
                           && stored.Value.StorageKey.EndsWith(".mov", StringComparison.Ordinal),
                    "a MOV is told apart by its brand and kept as QuickTime");
            }

            using (var web = new MemoryStream(VideoFixtures.WebM(5_000, 1280, 720)))
            {
                var stored = await storage.Save(web, "loop.webm", default);
                Check.True(stored.IsSuccess && stored.Value is { ContentType: "video/webm", DurationMs: 5_000, Width: 1280 },
                    "and a WebM is accepted, by its magic number, with what its header says");
            }

            using (var silent = new MemoryStream(VideoFixtures.Mp4(1_000, 10, 10, withMoov: false)))
            {
                var stored = await storage.Save(silent, "broken.mp4", default);
                Check.True(stored.IsSuccess && stored.Value.DurationMs is null,
                    "an MP4 whose running time cannot be read is stored without one - the upload decides what that means");
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
