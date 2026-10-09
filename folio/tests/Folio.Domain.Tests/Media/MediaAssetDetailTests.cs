using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class MediaAssetDetailTests
{
    public static void Run()
    {
        Check.Section("Media variants");
        VariantRules();

        Check.Section("Media assets / focal point");
        FocalPointRules();

        Check.Section("Media assets / duration");
        DurationRules();

        Check.Section("Media assets / placeholder");
        PlaceholderRules();

        Check.Section("Media assets / transfer details");
        TransferDetailRules();

        Check.Section("Media assets / variant sets");
        VariantSetRules();

        Check.Section("Media assets / fully populated");
        FullyPopulated();

        Check.Section("Media assets / a poster and subtitles");
        PosterAndCaptionRules();

        Check.Section("Media assets / where the pipeline is with it");
        StatusRules();

        Check.Section("Media assets / the name it was uploaded with");
        FileNameRules();
    }

    /// <summary>
    /// What the library calls a tile until it has a title: the file's own name, never the path a
    /// browser puts in front of it, and a name too long for the column keeps its extension.
    /// </summary>
    private static void FileNameRules()
    {
        var asset = MediaAsset.Create(UserId.New(), MediaKind.Image, "covers/a.png", "A radio mast at dusk", 1200, 630).Value;
        asset.RecordFileName(@"C:\fakepath\signal-loss-poster.jpg");
        Check.True(asset.OriginalFileName == "signal-loss-poster.jpg", "only the last part of a Windows path is kept");
        asset.RecordFileName("stills/harbour-cover.jpg");
        Check.True(asset.OriginalFileName == "harbour-cover.jpg", "and of a forward-slashed one");
        asset.RecordFileName("   ");
        Check.True(asset.OriginalFileName == "harbour-cover.jpg", "a blank name records nothing");
        asset.RecordFileName(new string('a', 300) + ".png");
        Check.True(asset.OriginalFileName!.Length == 260 && asset.OriginalFileName.EndsWith(".png", StringComparison.Ordinal),
            "a name longer than the column keeps its end, where the extension is");

        Check.Ok(asset.SetLibraryDetails(null, @"C:\Users\someone\Pictures\tbilisi-1.jpg", null, null, null), "library details take a file name");
        Check.True(asset.OriginalFileName == "tbilisi-1.jpg", "and keep the name, never the path it sat at");
        Check.Fails(asset.SetLibraryDetails(null, "/stills/" + new string('a', 261), null, null, null), "media.file_name",
            "a name past the limit is refused when it is typed, the path not counted");
    }

    /// <summary>
    /// SPEC 9's media row. An image is Processing until the worker has been through it, a video
    /// is Ready on arrival, a ladder means done, and a failure has to say why.
    /// </summary>
    private static void StatusRules()
    {
        var owner = new UserId(Guid.NewGuid());

        var image = MediaAsset.Create(owner, MediaKind.Image, "covers/a.png", "A cover").Value;
        Check.True(image.Status == MediaStatus.Processing && image.StatusReason is null,
            "an image starts Processing - stored, and waiting for its sizes");

        var video = MediaAsset.Create(owner, MediaKind.Video, "reels/a.mp4", null, durationMs: 1000).Value;
        Check.True(video.Status == MediaStatus.Ready,
            "a video is Ready on arrival - nothing here resizes one");

        var withLadder = MediaAsset.Create(owner, MediaKind.Image, "covers/b.png", "A cover",
            variants: new[] { Variant(MediaVariantFormat.WebP, 400) }).Value;
        Check.True(withLadder.Status == MediaStatus.Ready,
            "an image registered with its ladder already made is Ready");

        Check.Fails(image.MarkFailed(" "), "media.status_reason_required",
            "a failure with no reason is refused - it would be the silence the status exists to end");
        Check.Fails(image.MarkFailed(new string('x', MediaAsset.MaxStatusReason + 1)),
            "media.status_reason_long", "and a reason longer than fits is refused");

        Check.Ok(image.MarkFailed("  The file could not be decoded as an image.  "),
            "a failure with a reason is recorded");
        Check.True(image.Status == MediaStatus.Failed
                   && image.StatusReason == "The file could not be decoded as an image.",
            "as Failed, with the reason trimmed");

        Check.Ok(image.ReplaceVariants(new[] { Variant(MediaVariantFormat.WebP, 400) }),
            "a ladder arriving later");
        Check.True(image.Status == MediaStatus.Ready && image.StatusReason is null,
            "moves it to Ready and clears the old reason - the ladder is the pipeline's output");

        Check.Ok(image.ReplaceVariants(Array.Empty<MediaVariant>()), "an empty ladder");
        Check.True(image.Status == MediaStatus.Ready,
            "changes the variants and not the status: 'nothing produced' is not 'unfinished'");

        var small = MediaAsset.Create(owner, MediaKind.Image, "covers/c.png", "A tiny cover").Value;
        Check.Ok(small.MarkReady(), "an image narrower than the smallest size is marked Ready by hand");
        Check.True(small.Status == MediaStatus.Ready && small.Variants.Count == 0,
            "with no ladder, because the original serves");
    }

    private static void VariantRules()
    {
        Check.Fails(MediaVariant.Create(MediaVariantFormat.Avif, 0, "covers/a.avif", 1),
            "variant.width", "a variant zero pixels wide rejected");
        Check.Ok(MediaVariant.Create(MediaVariantFormat.Avif, 1, "covers/a.avif", 1),
            "a variant one pixel wide accepted");
        Check.Ok(MediaVariant.Create(MediaVariantFormat.Avif, 8000, "covers/a.avif", 1),
            "a variant at the widest allowed size accepted");
        Check.Fails(MediaVariant.Create(MediaVariantFormat.Avif, 8001, "covers/a.avif", 1),
            "variant.width", "a variant wider than the cap rejected");

        Check.Fails(MediaVariant.Create(MediaVariantFormat.WebP, 640, "   ", 1),
            "variant.storage_key", "a variant with a blank storage key rejected");
        Check.Ok(MediaVariant.Create(MediaVariantFormat.WebP, 640, new string('k', 500), 1),
            "a storage key at the length limit accepted");
        Check.Fails(MediaVariant.Create(MediaVariantFormat.WebP, 640, new string('k', 501), 1),
            "variant.storage_key", "an over-long storage key rejected");

        Check.Fails(MediaVariant.Create(MediaVariantFormat.Jpeg, 640, "covers/a.jpg", 0),
            "variant.bytes", "a variant of zero bytes rejected");
        Check.Fails(MediaVariant.Create(MediaVariantFormat.Jpeg, 640, "covers/a.jpg", -1),
            "variant.bytes", "a variant of negative bytes rejected");
        Check.Ok(MediaVariant.Create(MediaVariantFormat.Jpeg, 640, "covers/a.jpg", 1),
            "a variant of one byte accepted");

        var trimmed = MediaVariant.Create(MediaVariantFormat.Avif, 640, "  covers/a.avif  ", 4096).Value;
        Check.True(trimmed.StorageKey == "covers/a.avif", "variant storage key is trimmed");
        Check.True(trimmed.Format == MediaVariantFormat.Avif && trimmed.Width == 640
                   && trimmed.Bytes == 4096, "variant values survive creation");
    }

    private static void FocalPointRules()
    {
        // Half a focal point cannot be cropped to, and the missing axis would read as centre.
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover", focalX: 0.5m),
            "media.focal", "a focal point with only an x rejected");
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover", focalY: 0.5m),
            "media.focal", "a focal point with only a y rejected");

        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                focalX: 0m, focalY: 0m),
            "a focal point at the top left corner accepted");
        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                focalX: 1m, focalY: 1m),
            "a focal point at the bottom right corner accepted");
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                focalX: -0.001m, focalY: 0.5m),
            "media.focal", "a focal point left of the frame rejected");
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                focalX: 0.5m, focalY: 1.001m),
            "media.focal", "a focal point below the frame rejected");

        var asset = NewImage();
        Check.Ok(asset.SetFocalPoint(0.5m, 0.18m), "a focal point on the face accepted");
        Check.True(asset.FocalX == 0.5m && asset.FocalY == 0.18m, "the focal point survives the mutator");

        Check.Fails(asset.SetFocalPoint(0.5m, null), "media.focal", "dropping one axis rejected");
        Check.Fails(asset.SetFocalPoint(0.5m, 1.001m), "media.focal", "moving a focal point out of frame rejected");
        Check.True(asset.FocalX == 0.5m && asset.FocalY == 0.18m, "a rejected move changes nothing");

        Check.Ok(asset.SetFocalPoint(null, null), "clearing the focal point accepted");
        Check.True(asset.FocalX is null && asset.FocalY is null, "a cleared focal point is null on both axes");
    }

    private static void PosterAndCaptionRules()
    {
        var owner = UserId.New();
        var still = MediaAsset.Create(owner, MediaKind.Image, "stills/one.jpg", "A still").Value;
        var clip = MediaAsset.Create(owner, MediaKind.Video, "clips/one.mp4", null, durationMs: 4_000).Value;

        Check.Fails(still.SetPoster(MediaId.New()), "media.poster_kind", "an image takes no poster");
        Check.Fails(clip.SetPoster(clip.Id), "media.poster_self", "a video cannot be its own poster");
        Check.Ok(clip.SetPoster(still.Id), "a video takes a still as its poster");
        Check.True(clip.Poster == still.Id, "and keeps it");
        Check.Ok(clip.SetPoster(null), "and lets it go");

        Check.Fails(CaptionTrack.Create("", "Georgian", "subs/ka.vtt"), "media.captions_language", "a track needs a language");
        Check.Fails(CaptionTrack.Create("not a tag", null, "subs/x.vtt"), "media.captions_language", "and it is a language tag");
        Check.Fails(CaptionTrack.Create("ka", new string('l', 61), "subs/ka.vtt"), "media.captions_label", "a label is at most 60 chars");
        Check.Fails(CaptionTrack.Create("ka", "Georgian", " "), "media.captions_key", "a track needs its file");
        var ka = CaptionTrack.Create("ka", null, "subs/ka.vtt").Value;
        Check.True(ka.Label == "ka", "a track with no label is labelled by its language");

        Check.Fails(still.AddCaptions(ka), "media.captions_kind", "an image takes no subtitles");
        Check.Ok(clip.AddCaptions(ka), "a video takes a track");
        Check.Ok(clip.AddCaptions(CaptionTrack.Create("KA", "Georgian", "subs/ka2.vtt").Value), "the same language replaces, whatever its case");
        Check.True(clip.Captions.Count == 1 && clip.Captions[0].StorageKey == "subs/ka2.vtt", "so one track per language remains");
        foreach (var lang in new[] { "en", "de", "fr", "es", "it" })
            Check.Ok(clip.AddCaptions(CaptionTrack.Create(lang, null, $"subs/{lang}.vtt").Value), $"a {lang} track");
        Check.Fails(clip.AddCaptions(CaptionTrack.Create("pt", null, "subs/pt.vtt").Value), "media.captions_limit", "a seventh language is refused");
        Check.Fails(clip.RemoveCaptions("pt"), "media.captions_not_found", "removing a language the video has not got");
        Check.Ok(clip.RemoveCaptions("ka"), "a track is removed");
        Check.True(clip.Captions.Count == 5 && clip.Captions.All(c => c.Language != "ka"), "and is gone");
    }

    private static void DurationRules()
    {
        // A list that prints a length for some clips and a blank for others reads as broken.
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Video, "reels/clip.mp4"),
            "media.duration_required", "a video that does not know its length rejected");
        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Video, "reels/clip.mp4", durationMs: 1),
            "a video of one millisecond accepted");
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Video, "reels/clip.mp4", durationMs: 0),
            "media.duration", "a video of zero length rejected");
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover", durationMs: 0),
            "media.duration", "a zero duration on an image rejected");
        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.gif", "An animated cover", durationMs: 2400),
            "a duration on an image accepted");

        var video = NewVideo();
        Check.Fails(video.SetDuration(null), "media.duration_required", "a video cannot lose its duration");
        Check.Fails(video.SetDuration(0), "media.duration", "a video cannot be shortened to nothing");
        Check.True(video.DurationMs == 12_000, "a rejected duration change leaves the old value");
        Check.Ok(video.SetDuration(9_500), "a corrected duration accepted");
        Check.True(video.DurationMs == 9_500, "the duration survives the mutator");

        var image = NewImage();
        Check.Ok(image.SetDuration(null), "an image may have no duration");
        Check.True(image.DurationMs is null, "a cleared duration is null");
    }

    private static void PlaceholderRules()
    {
        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                placeholder: new string('p', 200)),
            "a placeholder at the length limit accepted");
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                placeholder: new string('p', 201)),
            "media.placeholder", "an over-long placeholder rejected");

        var asset = NewImage();
        Check.Fails(asset.SetPlaceholder(new string('p', 201)),
            "media.placeholder", "an over-long placeholder rejected by the mutator");
        Check.Ok(asset.SetPlaceholder("  LEHV6nWB2yk8pyo0adR*  "), "a blurhash accepted");
        Check.True(asset.Placeholder == "LEHV6nWB2yk8pyo0adR*", "the placeholder is trimmed");
        Check.Ok(asset.SetPlaceholder("   "), "a blank placeholder accepted");
        Check.True(asset.Placeholder is null, "a blank placeholder is stored as null");
    }

    private static void TransferDetailRules()
    {
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover", bytes: 0),
            "media.bytes", "a file of zero bytes rejected");
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover", bytes: -1),
            "media.bytes", "a file of negative bytes rejected");
        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover", bytes: 1),
            "a file of one byte accepted");

        // The shape only. Which type it actually is comes from the magic bytes, upstream.
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                contentType: "imageavif"),
            "media.content_type", "a content type with no slash rejected");
        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                contentType: "image/" + new string('x', 94)),
            "a content type at the length limit accepted");
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                contentType: "image/" + new string('x', 95)),
            "media.content_type", "an over-long content type rejected");

        var asset = NewImage();
        Check.Fails(asset.SetTransferDetails(0, "image/avif"), "media.bytes", "zero bytes rejected by the mutator");
        Check.Fails(asset.SetTransferDetails(1024, "imageavif"),
            "media.content_type", "a slashless content type rejected by the mutator");
        Check.True(asset.Bytes is null && asset.ContentType is null, "a rejected transfer update writes nothing");

        Check.Ok(asset.SetTransferDetails(1_048_576, "  image/avif  "), "a size and a media type accepted");
        Check.True(asset.Bytes == 1_048_576 && asset.ContentType == "image/avif",
            "the transfer details survive the mutator and are trimmed");
        Check.Ok(asset.SetTransferDetails(null, "   "), "clearing the transfer details accepted");
        Check.True(asset.Bytes is null && asset.ContentType is null, "cleared transfer details are null");
    }

    private static void VariantSetRules()
    {
        // (Format, Width) is what a srcset candidate is selected on, so a repeat is ambiguous.
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                variants: new[] { Variant(MediaVariantFormat.Avif, 640), Variant(MediaVariantFormat.Avif, 640) }),
            "media.variant_duplicate", "the same format and width twice rejected");
        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                variants: new[] { Variant(MediaVariantFormat.Avif, 640), Variant(MediaVariantFormat.WebP, 640) }),
            "one width in two formats accepted");
        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                variants: new[] { Variant(MediaVariantFormat.Avif, 640), Variant(MediaVariantFormat.Avif, 960) }),
            "one format at two widths accepted");

        Check.Ok(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                variants: VariantSet(24)),
            "a ladder at the variant cap accepted");
        Check.Fails(MediaAsset.Create(UserId.New(), MediaKind.Image, "x.avif", "Cover",
                variants: VariantSet(25)),
            "media.variants", "a ladder past the variant cap rejected");

        var asset = NewImage();
        Check.True(asset.Variants.Count == 0, "an asset starts with no variants");

        Check.Fails(asset.ReplaceVariants(VariantSet(25)), "media.variants",
            "an over-long ladder rejected by the mutator");
        Check.Fails(asset.ReplaceVariants(new[]
            {
                Variant(MediaVariantFormat.Jpeg, 1200), Variant(MediaVariantFormat.Jpeg, 1200)
            }),
            "media.variant_duplicate", "a duplicated pair rejected by the mutator");
        Check.True(asset.Variants.Count == 0, "a rejected replacement adds nothing");

        Check.Ok(asset.ReplaceVariants(VariantSet(24)), "a full ladder accepted by the mutator");
        Check.True(asset.Variants.Count == 24, "the ladder survives the mutator");

        var supplied = VariantSet(2);
        Check.Ok(asset.ReplaceVariants(supplied), "a shorter ladder replaces the old one wholesale");
        supplied.Add(Variant(MediaVariantFormat.Jpeg, 4000));
        Check.True(asset.Variants.Count == 2, "the stored ladder is a copy of the caller's list");
    }

    private static void FullyPopulated()
    {
        var owner = UserId.New();
        var ladder = VariantSet(24);

        var created = MediaAsset.Create(
            owner, MediaKind.Video, "  reels/ceo-ep4.mp4  ", "  Onise at the studio desk  ", 1920, 1080,
            focalX: 0.42m, focalY: 0.31m, durationMs: 187_400,
            placeholder: "  LEHV6nWB2yk8pyo0adR*  ", bytes: 84_320_512, contentType: "  video/mp4  ",
            variants: ladder);

        Check.Ok(created, "a fully populated video accepted");
        var asset = created.Value;

        Check.True(asset.OwnerId == owner && asset.Kind == MediaKind.Video, "owner and kind survive");
        Check.True(asset.StorageKey == "reels/ceo-ep4.mp4", "the storage key survives and is trimmed");
        Check.True(asset.AltText == "Onise at the studio desk", "the alt text survives and is trimmed");
        Check.True(asset.Width == 1920 && asset.Height == 1080, "the dimensions survive");
        Check.True(asset.FocalX == 0.42m && asset.FocalY == 0.31m, "the focal point survives");
        Check.True(asset.DurationMs == 187_400, "the duration survives");
        Check.True(asset.Placeholder == "LEHV6nWB2yk8pyo0adR*", "the placeholder survives and is trimmed");
        Check.True(asset.Bytes == 84_320_512, "the byte size survives");
        Check.True(asset.ContentType == "video/mp4", "the content type survives and is trimmed");
        Check.True(asset.Variants.Count == 24, "the whole variant ladder survives");
        Check.True(asset.Variants[0].Format == ladder[0].Format
                   && asset.Variants[0].Width == ladder[0].Width
                   && asset.Variants[0].StorageKey == ladder[0].StorageKey
                   && asset.Variants[0].Bytes == ladder[0].Bytes, "each variant survives intact");

        ladder.Add(Variant(MediaVariantFormat.Jpeg, 4000));
        Check.True(asset.Variants.Count == 24, "the ladder handed to Create is copied defensively");

        var image = MediaAsset.Create(
            owner, MediaKind.Image, "covers/folio.avif", "The folio cover, a portrait", 1200, 1600,
            focalX: 0.5m, focalY: 0.14m,
            placeholder: "LEHV6nWB2yk8pyo0adR*", bytes: 240_128, contentType: "image/avif",
            variants: VariantSet(3));

        Check.Ok(image, "a fully populated image accepted");
        Check.True(image.Value.DurationMs is null && image.Value.Variants.Count == 3,
            "an image needs no duration and keeps its variants");
    }

    private static MediaAsset NewImage() =>
        MediaAsset.Create(UserId.New(), MediaKind.Image, "covers/folio.avif", "The folio cover").Value;

    private static MediaAsset NewVideo() =>
        MediaAsset.Create(UserId.New(), MediaKind.Video, "reels/ceo-ep4.mp4", durationMs: 12_000).Value;

    private static MediaVariant Variant(MediaVariantFormat format, int width) =>
        MediaVariant.Create(format, width, $"covers/folio-{width}-{format}.bin", 40_960).Value;

    /// <summary>
    /// A ladder of the requested length whose format and width pairs are all distinct, so that
    /// only the cap under test can be the reason a set is rejected.
    /// </summary>
    private static List<MediaVariant> VariantSet(int count)
    {
        var formats = new[] { MediaVariantFormat.Avif, MediaVariantFormat.WebP, MediaVariantFormat.Jpeg };
        var set = new List<MediaVariant>();
        for (var i = 0; i < count; i++)
            set.Add(Variant(formats[i % formats.Length], 100 + i));
        return set;
    }
}
