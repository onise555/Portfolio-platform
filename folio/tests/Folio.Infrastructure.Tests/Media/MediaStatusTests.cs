using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.TestKit;
using Microsoft.EntityFrameworkCore;

namespace Folio.Infrastructure.Tests;

/// <summary>
/// The pipeline status survives the database, and a row written before the status existed reads
/// as the state the old code implied.
///
/// <para>The status shares the ladder's column. That is the decision worth testing from the
/// outside: the column is named VariantsJson and used to hold a bare array, and nothing was
/// migrated. So three things are asserted against the real store - the new shape round-trips, an
/// old-shape row still reads, and the first save after that read writes the new shape - and the
/// raw column is read with SQL for the last two, because going back through the converter would
/// make the test agree with itself.</para>
/// </summary>
public static class MediaStatusTests
{
    public static async Task Run(SqliteHarness harness)
    {
        Check.Section("Media / the pipeline status survives the store");

        var owner = new UserId(Guid.NewGuid());
        MediaId image, video, legacyEmpty, legacyLadder;

        await using (var db = harness.NewContext())
        {
            var a = MediaAsset.Create(owner, MediaKind.Image, "status/a.png", "A").Value;
            var v = MediaAsset.Create(owner, MediaKind.Video, "status/v.mp4", null, durationMs: 1200).Value;
            var e = MediaAsset.Create(owner, MediaKind.Image, "status/legacy-empty.png", "E").Value;
            var l = MediaAsset.Create(owner, MediaKind.Image, "status/legacy-ladder.png", "L").Value;

            Check.Ok(a.MarkFailed("The file could not be decoded as an image."), "an image that failed");

            db.MediaAssets.AddRange(a, v, e, l);
            await db.SaveChangesAsync();

            (image, video, legacyEmpty, legacyLadder) = (a.Id, v.Id, e.Id, l.Id);
        }

        await using (var db = harness.NewContext())
        {
            var a = await db.MediaAssets.SingleAsync(m => m.Id == image);
            Check.True(a.Status == MediaStatus.Failed
                       && a.StatusReason == "The file could not be decoded as an image.",
                "comes back Failed with its reason");

            var v = await db.MediaAssets.SingleAsync(m => m.Id == video);
            Check.True(v.Status == MediaStatus.Ready, "a video comes back Ready");
        }

        var stored = await harness.ScalarAsync(
            $"SELECT VariantsJson FROM MediaAssets WHERE Id = '{image.Value.ToString().ToUpperInvariant()}'")
            ?? await harness.ScalarAsync($"SELECT VariantsJson FROM MediaAssets WHERE Id = '{image.Value}'");

        Check.True(stored is not null && stored.Contains("\"Status\":\"Failed\"", StringComparison.Ordinal),
            stored is not null && stored.Contains("\"Status\":\"Failed\"", StringComparison.Ordinal)
                ? "and the column holds the status beside the ladder, as one document"
                : $"the column holds: {stored ?? "(null)"}");

        Check.Section("Media / a row from before the status existed still reads");

        // The shape the old code wrote: a bare array. One empty, one with a rung.
        await using (var db = harness.NewContext())
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE MediaAssets SET VariantsJson = '[]' WHERE Id = {legacyEmpty.Value}");
            await db.Database.ExecuteSqlAsync(
                $"UPDATE MediaAssets SET VariantsJson = '[{{\"Format\":\"WebP\",\"Width\":400,\"StorageKey\":\"status/legacy-ladder-400.webp\",\"Bytes\":10}}]' WHERE Id = {legacyLadder.Value}");
        }

        await using (var db = harness.NewContext())
        {
            var e = await db.MediaAssets.SingleAsync(m => m.Id == legacyEmpty);
            Check.True(e.Status == MediaStatus.Processing && e.Variants.Count == 0,
                "an old image with no ladder reads as Processing - still waiting, as it always was");

            var l = await db.MediaAssets.SingleAsync(m => m.Id == legacyLadder);
            Check.True(l.Status == MediaStatus.Ready && l.Variants.Count == 1,
                "and an old image with a ladder reads as Ready, with its ladder intact");

            // The worker's first pass over an old row moves its status, and that write is what
            // carries the column to the new shape - so the old one ages out without a migration.
            Check.Ok(e.MarkReady(), "the worker finishes with the old empty row");
            await db.SaveChangesAsync();
        }

        var rewritten = await harness.ScalarAsync(
            $"SELECT VariantsJson FROM MediaAssets WHERE Id = '{legacyEmpty.Value.ToString().ToUpperInvariant()}'")
            ?? await harness.ScalarAsync($"SELECT VariantsJson FROM MediaAssets WHERE Id = '{legacyEmpty.Value}'");

        Check.True(rewritten is not null && rewritten.TrimStart().StartsWith('{')
                   && rewritten.Contains("\"Status\":\"Ready\"", StringComparison.Ordinal),
            rewritten is not null && rewritten.TrimStart().StartsWith('{')
                ? "and the save that moves its status writes the new shape over the old"
                : $"the column still holds the old shape: {rewritten ?? "(null)"}");
    }
}
