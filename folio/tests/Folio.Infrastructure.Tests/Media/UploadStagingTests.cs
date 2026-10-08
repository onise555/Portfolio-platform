using Folio.Infrastructure.Media;
using Folio.TestKit;
using Microsoft.Extensions.Options;

namespace Folio.Infrastructure.Tests;

/// <summary>The parts on disk: saved, assembled in order, discarded whole.</summary>
public static class UploadStagingTests
{
    public static async Task Run()
    {
        Check.Section("Media uploads / the parts on disk");

        var root = Path.Combine(Path.GetTempPath(), $"folio-staging-{Guid.NewGuid():N}");
        try
        {
            var staging = new LocalUploadStaging(Options.Create(new MediaStorageOptions { Root = root }));
            var id = Guid.NewGuid();
            await staging.SavePart(id, 1, new MemoryStream(new byte[] { 4, 5, 6 }), default);
            await staging.SavePart(id, 0, new MemoryStream(new byte[] { 1, 2, 3 }), default);

            byte[] whole;
            await using (var assembled = await staging.Assemble(id, 2, default))
            {
                using var buffer = new MemoryStream();
                await assembled.CopyToAsync(buffer);
                whole = buffer.ToArray();
            }
            Check.True(whole.SequenceEqual(new byte[] { 1, 2, 3, 4, 5, 6 }), "the parts come back in index order, whatever order they were saved in");

            await staging.Discard(id, default);
            Check.True(!Directory.Exists(Path.Combine(root, "_uploads", id.ToString("N"))), "discarding removes the parts and their folder");
            await staging.Discard(id, default);
            Check.True(true, "and discarding twice is quiet");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
