using Folio.Domain.Common;

namespace Folio.Domain.Media;

public sealed class MediaAsset : AggregateRoot<MediaId>
{
#pragma warning disable CS8618 // EF Core materialization
    private MediaAsset() { }
#pragma warning restore CS8618

    public const int MaxPlaceholder = 200;
    public const int MaxContentType = 100;
    public const int MaxVariants = 24;
    public const int MaxStatusReason = 300;

    private MediaRendition _rendition = MediaRendition.Pending();
    private readonly List<CaptionTrack> _captions = new();

    private MediaAsset(
        MediaId id, UserId ownerId, MediaKind kind, string storageKey, string? altText,
        int? width, int? height, decimal? focalX, decimal? focalY, int? durationMs,
        string? placeholder, long? bytes, string? contentType, IReadOnlyList<MediaVariant> variants)
        : base(id)
    {
        OwnerId = ownerId;
        Kind = kind;
        StorageKey = storageKey;
        AltText = altText;
        Width = width;
        Height = height;
        FocalX = focalX;
        FocalY = focalY;
        DurationMs = durationMs;
        Placeholder = placeholder;
        Bytes = bytes;
        ContentType = contentType;

        // An image is not finished when it is stored: the worker still has to make the sizes a
        // page serves. A video is - nothing here resizes one - so it is servable at once.
        _rendition = kind == MediaKind.Image
            ? MediaRendition.Pending(variants)
            : MediaRendition.Served(variants);
    }

    /// <summary>
    /// Whose library this belongs to. Without it, listing the media library would hand every
    /// account every other account's uploads — including the covers of unpublished drafts.
    /// </summary>
    public UserId OwnerId { get; private set; }

    public MediaKind Kind { get; private set; }
    public string StorageKey { get; private set; }
    public string? AltText { get; private set; }
    public int? Width { get; private set; }
    public int? Height { get; private set; }

    /// <summary>
    /// The still shown before a video plays - an image from the library. Null for anything
    /// that is not a video, and for a video until the owner picks one; a player then shows
    /// the first frame, or a black box, which is the reason this exists.
    /// </summary>
    public MediaId? Poster { get; private set; }

    /// <summary>Subtitle tracks, one per language, on a video; empty on anything else.</summary>
    public IReadOnlyList<CaptionTrack> Captions => _captions;

    public const int MaxCaptions = 6;

    public Result SetPoster(MediaId? poster)
    {
        if (Kind != MediaKind.Video)
            return Result.Fail(new Error("media.poster_kind", "Only a video takes a poster; a picture is its own."));
        if (poster == Id)
            return Result.Fail(new Error("media.poster_self", "A video cannot be its own poster; pick a still."));
        Poster = poster;
        return Result.Ok();
    }

    /// <summary>Adds a track; the one already in that language is replaced, whatever its case.</summary>
    public Result AddCaptions(CaptionTrack track)
    {
        if (Kind != MediaKind.Video)
            return Result.Fail(new Error("media.captions_kind", "Only a video carries subtitles."));
        var same = _captions.FindIndex(c => string.Equals(c.Language, track.Language, StringComparison.OrdinalIgnoreCase));
        if (same < 0 && _captions.Count >= MaxCaptions)
            return Result.Fail(new Error("media.captions_limit", $"At most {MaxCaptions} subtitle tracks on a video."));
        if (same >= 0) _captions[same] = track; else _captions.Add(track);
        return Result.Ok();
    }

    public Result RemoveCaptions(string? language)
    {
        var tag = language?.Trim() ?? string.Empty;
        var removed = _captions.RemoveAll(c => string.Equals(c.Language, tag, StringComparison.OrdinalIgnoreCase));
        return removed == 0
            ? Result.Fail(new Error("media.captions_not_found", "No subtitles in that language on this video."))
            : Result.Ok();
    }

    /// <summary>
    /// Where the subject actually sits, as a fraction of the width and of the height, so that
    /// anything cropping this image knows what it may not cut.
    ///
    /// <para>One cover is rendered in three shapes: a short wide strip in an index row, a tall
    /// banner at the head of a case study, and an og:image at exactly 1200x630. Automatic centre
    /// cropping serves the first well and mutilates the others, and on a portrait it takes the
    /// head off. Nothing downstream can repair that, because by then the pixels are gone. Two
    /// numbers stored once fix all three at the same time, which is why this is a field on the
    /// asset rather than a per-surface styling decision argued about at each call site.</para>
    ///
    /// <para>Both axes or neither. Half a focal point cannot be cropped to, and storing one axis
    /// alone would leave a renderer reading the missing one as centre, which is the silent wrong
    /// crop this field exists to prevent.</para>
    /// </summary>
    public decimal? FocalX { get; private set; }

    /// <inheritdoc cref="FocalX"/>
    public decimal? FocalY { get; private set; }

    /// <summary>
    /// How long a video runs, in milliseconds, and required for video.
    ///
    /// <para>Every surface that lists a clip wants to print its length before a single frame is
    /// fetched, and a list showing a duration for some clips and a blank for others reads as
    /// broken rather than as incomplete. Demanding it at creation puts the cost on the one
    /// upload that knows the answer instead of on every page that asks.</para>
    /// </summary>
    public int? DurationMs { get; private set; }

    /// <summary>
    /// A blurhash or LQIP string: the few dozen characters that let a page paint the image's own
    /// colours in its own box while the real file is still in flight. Without one the layout
    /// holds an empty rectangle, which is the blank flash that makes a gallery feel broken on a
    /// slow connection. Capped short because it ships inside the HTML of every listing that
    /// mentions the asset, and anything longer is a thumbnail smuggled in as a string.
    /// </summary>
    public string? Placeholder { get; private set; }

    /// <summary>
    /// Size of the original file. Kept so a library view can say what an asset costs before it
    /// is chosen as a cover, which is a judgement nobody can make from a thumbnail.
    /// </summary>
    public long? Bytes { get; private set; }

    /// <summary>
    /// The media type this file is served as, for example <c>image/avif</c>.
    ///
    /// <para>It comes from the file's magic bytes, never from the extension: an extension is a
    /// claim made by whoever uploaded the file, and a mislabelled one either refuses to render or
    /// gets served as something the browser is willing to execute. Sniffing those bytes is the
    /// uploader's job and not this type's, so what is validated here is only the shape of the
    /// answer, a length and a slash, rather than membership of a list of known types.</para>
    /// </summary>
    public string? ContentType { get; private set; }

    /// <summary>A name for the admin. A storage key is generated and unreadable.</summary>
    public string? Title { get; private set; }

    /// <summary>The name the file arrived under, kept because it is what the owner recognises.</summary>
    public string? OriginalFileName { get; private set; }

    /// <summary>
    /// A digest of the bytes. Without it the same image uploaded twice becomes two records, two
    /// files and two things to keep in step - and a library the owner stops trusting.
    /// </summary>
    public string? Checksum { get; private set; }

    /// <summary>
    /// The licence the file is used under, and the wording it requires. On stock or Creative
    /// Commons material the attribution is a condition of use rather than a courtesy, and a
    /// portfolio that drops it is in breach.
    /// </summary>
    public string? License { get; private set; }

    public string? Attribution { get; private set; }

    /// <summary>
    /// The pre-rendered encodings this asset can be served as.
    ///
    /// <para>Format and width together must be unique, because that pair is exactly what a
    /// srcset candidate is selected on. Two rows claiming the same pair mean one of them points
    /// at a stale file and the renderer has no way to tell which, so the page would serve the
    /// wrong bytes at full confidence. The cap exists because the whole set is written into the
    /// markup of every page that shows the image.</para>
    /// </summary>
    public IReadOnlyList<MediaVariant> Variants => _rendition.Variants;

    /// <summary>
    /// Where the asset is in the pipeline. An image starts <see cref="MediaStatus.Processing"/>
    /// and the worker moves it on; a video is <see cref="MediaStatus.Ready"/> from the start.
    /// </summary>
    public MediaStatus Status => _rendition.Status;

    /// <summary>Why the pipeline gave up, when it did. Null otherwise.</summary>
    public string? StatusReason => _rendition.Reason;

    public static Result<MediaAsset> Create(
        UserId ownerId, MediaKind kind, string storageKey,
        string? altText = null, int? width = null, int? height = null,
        decimal? focalX = null, decimal? focalY = null, int? durationMs = null,
        string? placeholder = null, long? bytes = null, string? contentType = null,
        IReadOnlyList<MediaVariant>? variants = null)
    {
        if (string.IsNullOrWhiteSpace(storageKey) || storageKey.Trim().Length > 500)
            return Result<MediaAsset>.Fail(new Error("media.storage_key", "Storage key is required (max 500 chars)."));

        if (kind == MediaKind.Image && string.IsNullOrWhiteSpace(altText))
            return Result<MediaAsset>.Fail(new Error("media.alt_required",
                "Images cannot exist without alt text — accessibility is an invariant here."));

        if (altText is { Length: > 300 })
            return Result<MediaAsset>.Fail(new Error("media.alt_long", "Alt text exceeds 300 characters."));

        if (width.HasValue != height.HasValue
            || (width is { } w && w <= 0)
            || (height is { } h && h <= 0))
            return Result<MediaAsset>.Fail(new Error("media.dimensions",
                "Width and height must be provided together and be positive."));

        var focal = ValidateFocalPoint(focalX, focalY);
        if (focal.IsFailure) return Result<MediaAsset>.Fail(focal.Error);

        var duration = ValidateDuration(kind, durationMs);
        if (duration.IsFailure) return Result<MediaAsset>.Fail(duration.Error);

        var lqip = ValidatePlaceholder(placeholder);
        if (lqip.IsFailure) return Result<MediaAsset>.Fail(lqip.Error);

        var transfer = ValidateTransferDetails(bytes, contentType);
        if (transfer.IsFailure) return Result<MediaAsset>.Fail(transfer.Error);

        var encodings = variants ?? Array.Empty<MediaVariant>();
        var variantCheck = ValidateVariants(encodings);
        if (variantCheck.IsFailure) return Result<MediaAsset>.Fail(variantCheck.Error);

        return Result<MediaAsset>.Ok(new MediaAsset(
            MediaId.New(), ownerId, kind, storageKey.Trim(), altText?.Trim(), width, height,
            focalX, focalY, durationMs, OptionalText.Clean(placeholder), bytes, OptionalText.Clean(contentType),
            encodings.ToList()));
    }

    /// <summary>
    /// The pipeline finished and there was nothing to make: a source narrower than the smallest
    /// size a page asks for, which the original serves perfectly well. Ready, with no ladder.
    /// </summary>
    public Result MarkReady()
    {
        _rendition = _rendition with { Status = MediaStatus.Ready, Reason = null };
        return Result.Ok();
    }

    /// <summary>
    /// The pipeline gave up, and says why. The reason is required: a Failed with no reason is
    /// the same silence this status exists to end.
    /// </summary>
    public Result MarkFailed(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Result.Fail(new Error("media.status_reason_required",
                "A failed asset has to say why, or nobody can fix it."));

        if (reason.Trim().Length > MaxStatusReason)
            return Result.Fail(new Error("media.status_reason_long",
                $"A status reason is at most {MaxStatusReason} chars."));

        _rendition = _rendition with { Status = MediaStatus.Failed, Reason = reason.Trim() };
        return Result.Ok();
    }

    /// <summary>
    /// A new file behind the same asset: the id, the alt text, the focal point, the library
    /// details and every place that uses it stay; the bytes, their size and type, the frame and
    /// the renditions are the new file's. Renditions start again - an image goes back to
    /// Processing for the worker to resize, a video is servable at once - and the placeholder is
    /// dropped, because a blur of the old picture under the new one is the wrong picture.
    ///
    /// <para>The kind may not change. A cover is an image wherever it is used, and replacing it
    /// with a video would break every page that draws it as one; a different kind of file is a
    /// new asset.</para>
    /// </summary>
    public Result ReplaceFile(
        MediaKind kind, string storageKey, int? width, int? height, long? bytes, string? contentType, int? durationMs)
    {
        if (kind != Kind)
            return Result.Fail(new Error("media.kind_mismatch",
                $"A {Kind} can only be replaced by another {Kind}; upload a different kind of file as a new asset."));

        if (string.IsNullOrWhiteSpace(storageKey) || storageKey.Trim().Length > 500)
            return Result.Fail(new Error("media.storage_key", "Storage key is required (max 500 chars)."));

        if (width.HasValue != height.HasValue || (width is { } w && w <= 0) || (height is { } h && h <= 0))
            return Result.Fail(new Error("media.dimensions",
                "Width and height must be provided together and be positive."));

        var duration = ValidateDuration(kind, durationMs);
        if (duration.IsFailure) return duration;

        var transfer = ValidateTransferDetails(bytes, contentType);
        if (transfer.IsFailure) return transfer;

        StorageKey = storageKey.Trim();
        Width = width;
        Height = height;
        Bytes = bytes;
        ContentType = OptionalText.Clean(contentType);
        DurationMs = durationMs;
        Placeholder = null;
        _rendition = kind == MediaKind.Image ? MediaRendition.Pending() : MediaRendition.Served();
        return Result.Ok();
    }

    public Result UpdateDimensions(int? width, int? height)
    {
        if (width.HasValue != height.HasValue
            || (width is { } w && w <= 0)
            || (height is { } h && h <= 0))
            return Result.Fail(new Error("media.dimensions",
                "Width and height must be provided together and be positive."));

        Width = width;
        Height = height;
        return Result.Ok();
    }

    public Result UpdateAltText(string? altText)
    {
        if (Kind == MediaKind.Image && string.IsNullOrWhiteSpace(altText))
            return Result.Fail(new Error("media.alt_required", "Images cannot lose their alt text."));
        if (altText is { Length: > 300 })
            return Result.Fail(new Error("media.alt_long", "Alt text exceeds 300 characters."));
        AltText = altText?.Trim();
        return Result.Ok();
    }

    /// <summary>
    /// Moves the focal point, or clears it by passing null for both axes. Clearing is a real
    /// choice: an asset with no subject worth protecting is better off saying so than carrying a
    /// point somebody guessed.
    /// </summary>
    public Result SetFocalPoint(decimal? x, decimal? y)
    {
        var check = ValidateFocalPoint(x, y);
        if (check.IsFailure) return check;

        FocalX = x;
        FocalY = y;
        return Result.Ok();
    }

    /// <summary>
    /// The library metadata: what the owner calls it, what it arrived as, what it hashes to and
    /// what licence it carries. Separate from the framing and the rendition because this is
    /// paperwork rather than presentation, and it is edited at a different moment.
    /// </summary>
    public Result SetLibraryDetails(
        string? title, string? originalFileName, string? checksum, string? license, string? attribution)
    {
        if (title is not null && title.Trim().Length > 120)
            return Result.Fail(new Error("media.title", "A title is at most 120 chars."));
        // A name, not a path: where the file sat on somebody's disk is neither the library's
        // business nor something to show on a tile.
        var fileName = FileNameOf(originalFileName);
        if (fileName is { Length: > 260 })
            return Result.Fail(new Error("media.file_name", "A file name is at most 260 chars."));
        if (license is not null && license.Trim().Length > 120)
            return Result.Fail(new Error("media.license", "A licence is at most 120 chars."));
        if (attribution is not null && attribution.Trim().Length > 300)
            return Result.Fail(new Error("media.attribution", "An attribution is at most 300 chars."));

        // Fixed length and hexadecimal: it holds a SHA-256 digest, and anything else in the
        // column would be a value that looks like a checksum and matches nothing.
        var digest = string.IsNullOrWhiteSpace(checksum) ? null : checksum.Trim().ToLowerInvariant();
        if (digest is not null && (digest.Length != 64 || !digest.All(Uri.IsHexDigit)))
            return Result.Fail(new Error("media.checksum", "A checksum is 64 hexadecimal characters."));

        Title = OptionalText.Clean(title);
        OriginalFileName = fileName;
        Checksum = digest;
        License = OptionalText.Clean(license);
        Attribution = OptionalText.Clean(attribution);
        return Result.Ok();
    }

    /// <summary>
    /// The name the file had on the owner's computer, as the upload carried it - what the library
    /// calls a tile ("signal-loss-poster.jpg") until it is given a title. Only the last part of a
    /// path is kept (a browser may send "C:\fakepath\…"), and a name longer than the column holds
    /// keeps its end, where the extension is. A blank name records nothing.
    /// </summary>
    public void RecordFileName(string? fileName)
    {
        var name = FileNameOf(fileName);
        if (name is null) return;
        OriginalFileName = name.Length > 260 ? name[^260..] : name;
    }

    /// <summary>The last part of a path, trimmed; null when nothing is left.</summary>
    private static string? FileNameOf(string? value)
    {
        var name = value?.Replace('\\', '/').Split('/').LastOrDefault()?.Trim();
        return string.IsNullOrEmpty(name) ? null : name;
    }

    public Result SetPlaceholder(string? placeholder)
    {
        var check = ValidatePlaceholder(placeholder);
        if (check.IsFailure) return check;

        Placeholder = OptionalText.Clean(placeholder);
        return Result.Ok();
    }

    /// <summary>
    /// Sets the two facts that describe the bytes on the wire. They travel together because they
    /// are learned together, when the upload is read: knowing the size of a file whose type is
    /// unrecorded describes nothing anyone can act on.
    /// </summary>
    public Result SetTransferDetails(long? bytes, string? contentType)
    {
        var check = ValidateTransferDetails(bytes, contentType);
        if (check.IsFailure) return check;

        Bytes = bytes;
        ContentType = OptionalText.Clean(contentType);
        return Result.Ok();
    }

    public Result SetDuration(int? durationMs)
    {
        var check = ValidateDuration(Kind, durationMs);
        if (check.IsFailure) return check;

        DurationMs = durationMs;
        return Result.Ok();
    }

    /// <summary>
    /// Swaps the whole set at once, because that is how a re-encode arrives: the pipeline runs
    /// again and produces a new complete ladder. Adding one variant at a time would leave the
    /// asset briefly advertising a mixture of two runs, which is a srcset pointing at files that
    /// were never rendered from the same source.
    /// </summary>
    public Result ReplaceVariants(IReadOnlyList<MediaVariant> variants)
    {
        var check = ValidateVariants(variants);
        if (check.IsFailure) return check;

        // A ladder is the pipeline's output, so having one means the pipeline is done: Ready, and
        // any earlier failure is over. An empty ladder changes the variants and nothing else -
        // "nothing produced" is not the same claim as "finished", and MarkReady makes that one.
        _rendition = variants.Count > 0
            ? new MediaRendition(MediaStatus.Ready, null, variants.ToList())
            : _rendition with { Variants = Array.Empty<MediaVariant>() };

        return Result.Ok();
    }

    private static Result ValidateFocalPoint(decimal? x, decimal? y)
    {
        if (x.HasValue != y.HasValue
            || (x is { } fx && fx is < 0m or > 1m)
            || (y is { } fy && fy is < 0m or > 1m))
            return Result.Fail(new Error("media.focal",
                "A focal point needs both axes, each between 0 and 1."));

        return Result.Ok();
    }

    private static Result ValidateDuration(MediaKind kind, int? durationMs)
    {
        if (durationMs is { } ms && ms <= 0)
            return Result.Fail(new Error("media.duration",
                "Duration must be greater than zero milliseconds."));

        if (kind == MediaKind.Video && durationMs is null)
            return Result.Fail(new Error("media.duration_required",
                "A video has to know how long it runs."));

        return Result.Ok();
    }

    private static Result ValidatePlaceholder(string? placeholder)
    {
        if (placeholder is not null && placeholder.Trim().Length > MaxPlaceholder)
            return Result.Fail(new Error("media.placeholder",
                $"Placeholder is at most {MaxPlaceholder} chars."));

        return Result.Ok();
    }

    private static Result ValidateTransferDetails(long? bytes, string? contentType)
    {
        if (bytes is { } size && size <= 0)
            return Result.Fail(new Error("media.bytes", "Byte size must be greater than zero."));

        var type = OptionalText.Clean(contentType);
        if (type is not null && (type.Length > MaxContentType || !type.Contains('/')))
            return Result.Fail(new Error("media.content_type",
                $"Content type must read as type/subtype (max {MaxContentType} chars)."));

        return Result.Ok();
    }

    private static Result ValidateVariants(IReadOnlyList<MediaVariant> variants)
    {
        if (variants.Count > MaxVariants)
            return Result.Fail(new Error("media.variants", $"At most {MaxVariants} variants."));

        if (variants.Select(v => (v.Format, v.Width)).Distinct().Count() != variants.Count)
            return Result.Fail(new Error("media.variant_duplicate",
                "Each format and width pair may appear once."));

        return Result.Ok();
    }
}
