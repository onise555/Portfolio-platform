using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class MediaTests
{
    public static void Run()
    {
        Check.Section("Media assets");

        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "covers/folio.png"),
            "media.alt_required", "image without alt text rejected");
        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Video, "reels/ceo-ep4.mp4"), "video without alt allowed");
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.png", "Cover", width: 800),
            "media.dimensions", "one-sided dimensions rejected");
        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.png", "Folio cover image", 1200, 630),
            "image with alt and dimensions accepted");

        var image = MediaAsset.Create(UserId.New(), MediaKind.Image, "x.png", "Folio cover image").Value;
        Check.Fails(image.UpdateAltText("  "), "media.alt_required", "image cannot lose alt text");
    }
}
