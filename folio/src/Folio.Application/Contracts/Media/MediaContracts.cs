namespace Folio.Application.Contracts;

public sealed record MediaVariantDto(string Format, int Width, string StorageKey, long Bytes);

/// <summary>
/// The library at a glance - the counts on its filter chips and its line of room: every file,
/// each kind, the ones nothing uses, what they weigh in bytes, and what the library may hold
/// (null when whoever runs the site set no limit).
/// </summary>
public sealed record MediaSummaryDto(int Files, int Images, int Videos, int Models, int Unused, long Bytes, long? LimitBytes);

/// <summary>
/// Everything a renderer needs to place one image well. The focal point and the placeholder are
/// not decoration: without the first, a portrait is centre-cropped and loses its subject in the
/// og:image; without the second, the page reflows when the bytes arrive.
/// </summary>
public sealed record MediaAssetDto(
    Guid Id, string Kind, string StorageKey, string? AltText, int? Width, int? Height,
    decimal? FocalX, decimal? FocalY, int? DurationMs, string? Placeholder,
    long? Bytes, string? ContentType, IReadOnlyList<MediaVariantDto> Variants,

    /// <summary>
    /// Processing, Ready or Failed - and when Failed, why. The owner's library is the one place
    /// this is shown: a visitor is served the original either way, and a page that said
    /// "processing" under a picture that renders fine would be describing the server, not the
    /// image.
    /// </summary>
    string Status, string? StatusReason,

    /// <summary>
    /// The filing the library-details route writes - what the owner calls it, what it arrived
    /// as, its digest, its licence and the attribution the licence asks for. The route replaces
    /// all five at once, and they were never read back: an editor could not show what was stored,
    /// so saving one of them blanked the other four.
    /// </summary>
    string? Title = null, string? OriginalFileName = null, string? Checksum = null,
    string? License = null, string? Attribution = null,

    /// <summary>
    /// How many places point at it - covers, blocks, facets, logos, a page's social image - which
    /// is the number a delete is refused with. Counted on the single read only; a list leaves it
    /// null rather than walk every reference once per row.
    /// </summary>
    int? Usages = null,

    /// <summary>A video's still and its subtitle tracks; null on anything that is not a video.</summary>
    Guid? PosterId = null, IReadOnlyList<CaptionTrackDto>? Captions = null,

    /// <summary>When it came into the library, on the library's reads - "uploaded 28 Sep" on its facts line.</summary>
    DateTimeOffset? UploadedAt = null);

/// <summary>One subtitle track on a video, with the address a player loads it from.</summary>
public sealed record CaptionTrackDto(string Language, string Label, string Url);

/// <summary>
/// One place something is used, so a refused delete can show where instead of how many.
///
/// <para><c>Kind</c> names what holds the reference: WorkItem, Portfolio, Skill, Profession,
/// Section, Experience, Education, Certificate, Thread, ShareLink, MediaCollection,
/// SiteSettings, User or Page. <c>Id</c> is that thing's own id - for the parts of a portfolio
/// (a skill, a section, a profession, an entry) it is the portfolio's, because those have no id
/// of their own and are edited on the portfolio's screens. <c>Title</c> is what a person
/// recognises it by; <c>Field</c> says which part of it holds the reference, such as
/// <c>coverImage</c>, <c>blocks</c>, <c>facets.code.techStack</c> or <c>filter.tags</c>.</para>
/// </summary>
public sealed record UsageDto(string Kind, Guid Id, string Title, string Field);

/// <summary>
/// How many places hold one entry: the number beside a row of the vocabulary, and always the
/// length of the list <see cref="UsageDto"/> rows its "Used in…" opens - the same sites, the bin
/// included. Zero is an entry nothing uses, which is the one a delete is allowed for.
/// </summary>
public sealed record UsageCountDto(Guid Id, int Places);

/// <summary>What a taxonomy merge did: the entry that survived, and how many holders now name it instead.</summary>
public sealed record TaxonomyMergeDto(Guid IntoId, int Repointed);
