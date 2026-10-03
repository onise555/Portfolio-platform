using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>The media library's remaining stable error codes, each provoked once (BUILD-PLAN C45).</summary>
public static class MediaErrorTests
{
    public static void Run()
    {
        Check.Section("Media / Error codes");

        var owner = UserId.New();
        Check.Fails(MediaAsset.Create(owner, MediaKind.Image, "  ", "A cover"), "media.storage_key", "blank storage key rejected");
        Check.Fails(MediaAsset.Create(owner, MediaKind.Image, "covers/one.jpg", new string('a', 301)),
            "media.alt_long", "301-character alt text rejected");

        var asset = MediaAsset.Create(owner, MediaKind.Image, "covers/one.jpg", "A cover").Value;
        Check.Fails(asset.UpdateAltText(new string('a', 301)), "media.alt_long", "alt text cannot grow past 300 characters");
        Check.Fails(asset.SetLibraryDetails(new string('t', 121), null, null, null, null), "media.title", "121-character title rejected");
        Check.Fails(asset.SetLibraryDetails(null, new string('f', 261), null, null, null), "media.file_name", "261-character file name rejected");
        Check.Fails(asset.SetLibraryDetails(null, null, null, new string('l', 121), null), "media.license", "121-character licence rejected");
        Check.Fails(asset.SetLibraryDetails(null, null, null, null, new string('a', 301)), "media.attribution", "301-character attribution rejected");
        Check.Fails(asset.SetLibraryDetails(null, null, "not-a-digest", null, null), "media.checksum", "a checksum that is not 64 hex characters rejected");
        Check.Ok(asset.SetLibraryDetails("Cover", "one.jpg", new string('a', 64), "CC BY 4.0", "Photo by Nino"),
            "well-formed library details accepted");

        var collection = MediaCollection.Create(owner, "Storyboards", MediaCollectionKind.Loose).Value;
        var tooMany = Enumerable.Range(0, MediaCollection.MaxItems + 1)
            .Select(i => new MediaCollectionItem(MediaId.New(), i)).ToList();
        Check.Fails(collection.ReplaceItems(tooMany), "collection.items_limit", "401 images in a collection rejected");
    }
}
