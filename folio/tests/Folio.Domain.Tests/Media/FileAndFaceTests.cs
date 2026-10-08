using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Portfolios;
using Folio.Domain.Sharing;
using Folio.TestKit;

namespace Folio.Domain.Tests;

/// <summary>
/// A new file behind an existing asset, and a face of the portfolio that names its audience and a
/// label short enough for the header.
/// </summary>
public static class FileAndFaceTests
{
    public static void Run()
    {
        Check.Section("Media / a new file behind the same asset");

        var owner = UserId.New();
        var image = MediaAsset.Create(owner, MediaKind.Image, "2026/09/old.png", "The old cover", 1200, 630,
            placeholder: "LKO2?U%2Tw=w]~RBVZRi};RPxuwH").Value;
        image.ReplaceVariants(new[] { MediaVariant.Create(MediaVariantFormat.WebP, 640, "2026/09/old-640.webp", 9_000).Value });
        image.SetFocalPoint(0.3m, 0.4m);

        Check.Fails(image.ReplaceFile(MediaKind.Video, "2026/10/new.mp4", 1920, 1080, 10_000, "video/mp4", 5_000),
            "media.kind_mismatch", "a picture is not replaced by a clip; every page drawing it as a picture would break");

        Check.Ok(image.ReplaceFile(MediaKind.Image, "2026/10/new.png", 2400, 1260, 80_000, "image/png", null),
            "an image is replaced by another image");
        Check.True(image is { StorageKey: "2026/10/new.png", Width: 2400, Height: 1260, Bytes: 80_000, ContentType: "image/png" },
            "the bytes, size and type are the new file's");
        Check.True(image.AltText == "The old cover" && image.FocalX == 0.3m,
            "the alt text and the focal point stay, because they describe what the picture is of");
        Check.True(image.Variants.Count == 0 && image.Status == MediaStatus.Processing && image.Placeholder is null,
            "the renditions start again and the old blur goes, since both were of the old picture");

        var clip = MediaAsset.Create(owner, MediaKind.Video, "2026/09/clip.mp4", durationMs: 4_000).Value;
        Check.Fails(clip.ReplaceFile(MediaKind.Video, "2026/10/clip.mp4", null, null, 9_000, "video/mp4", null),
            "media.duration_required", "a replacing clip has to say how long it runs too");
        Check.Ok(clip.ReplaceFile(MediaKind.Video, "2026/10/clip.mp4", 1920, 1080, 9_000, "video/mp4", 6_500),
            "and when it does, it replaces the old one");
        Check.True(clip.DurationMs == 6_500 && clip.Status == MediaStatus.Ready, "servable at once, at its new length");

        Check.Section("Portfolio / a face names its audience and a short label");

        var slug = Slug.Create("engineer").Value;
        var discipline = new[] { DisciplineId.New() };

        Check.Fails(Profession.Create(slug, "Backend engineer", null, discipline, true, shortLabel: new string('x', 17)),
            "profession.short_label", "a label longer than the header switch can hold is refused");

        var face = Profession.Create(slug, "Backend engineer", null, discipline, false,
            shortLabel: "  Backend ", lens: AudienceLens.Engineer).Value;
        Check.True(face is { ShortLabel: "Backend", Lens: AudienceLens.Engineer },
            "a face keeps its short label, trimmed, and the audience it speaks to");
        Check.True(Profession.Create(slug, "Everyone", null, discipline, false, lens: AudienceLens.None).Value.Lens is null,
            "None names no audience, which is what no lens already says");

        var made = face.AsDefault(true);
        Check.True(made is { IsDefault: true, ShortLabel: "Backend", Lens: AudienceLens.Engineer },
            "and marking it the default keeps both");
    }
}
