using System.Text;
using Folio.Infrastructure.Media;
using Folio.TestKit;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>The two refusals local storage answers before it writes anything (BUILD-PLAN C45).</summary>
public static class MediaStorageErrorTests
{
    public static async Task Run()
    {
        Check.Section("Media / what storage refuses before writing");

        var root = Path.Combine(Path.GetTempPath(), $"folio-media-{Guid.NewGuid():N}");
        try
        {
            var tiny = new LocalMediaStorage(Options.Create(new MediaStorageOptions { Root = root, MaxBytes = 16 }));
            using (var big = new MemoryStream(new byte[17]))
                Check.Fails(await tiny.Save(big, "cover.png", default), "media.too_large", "a file over the configured size is refused");

            var roomy = new LocalMediaStorage(Options.Create(new MediaStorageOptions { Root = root }));
            using (var text = new MemoryStream(Encoding.ASCII.GetBytes("hello, this is not an image")))
                Check.Fails(await roomy.Save(text, "cover.png", default), "media.unsupported_type",
                    "a file whose bytes match no accepted signature is refused, whatever its name says");

            Check.True(!Directory.Exists(root) || !Directory.EnumerateFileSystemEntries(root).Any(),
                "and neither refusal wrote anything to disk");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
