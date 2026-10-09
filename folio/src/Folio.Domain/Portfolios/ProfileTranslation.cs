using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Domain.Portfolios;

/// <summary>
/// The profile said again in another language: the headline, the bio, the availability note,
/// how soon the owner answers, and the titles the owner gave their sections. Per portfolio and optional, in the shape
/// <see cref="Translation"/> set for work items (SPEC 19): a missing one is normal and the
/// page falls back to the language the profile was written in.
///
/// <para>Not the name, not the contact: those are the same in every language, and a field that
/// is translated is a field that can drift. The place is the exception the sheet makes: a Georgian
/// page says "თბილისი, საქართველო", not "Tbilisi, Georgia" - so it may be said again here, and
/// left empty it reads as written.</para>
/// </summary>
public sealed record ProfileTranslation(
    string Language, string? Headline, string? Bio, string? AvailabilityNote,
    IReadOnlyDictionary<string, string> SectionTitles)
{
    public const int MaxSectionTitle = 80;
    public const int MaxSectionTitles = 20;
    public const int MaxFaces = 12;

    /// <summary>
    /// Each face's headline and bio in this language, keyed by the face's slug. A face missing
    /// here, or a field left empty, reads in the language it was written in.
    /// </summary>
    public IReadOnlyDictionary<string, FaceTranslation> Faces { get; init; } =
        new Dictionary<string, FaceTranslation>(StringComparer.Ordinal);

    /// <summary>"Answers in", in this language; empty reads the profile's own.</summary>
    public string? ResponseTime { get; init; }

    /// <summary>Where the owner is, in this language; empty reads the profile's own.</summary>
    public string? Location { get; init; }

    public static Result<ProfileTranslation> Create(
        string? language, string? headline, string? bio, string? availabilityNote,
        IReadOnlyDictionary<string, string>? sectionTitles = null,
        IReadOnlyDictionary<string, FaceTranslation>? faces = null,
        string? responseTime = null, string? location = null)
    {
        var code = Translation.Normalise(language);
        if (!Translation.IsSupported(code))
            return Result<ProfileTranslation>.Fail(new Error("translation.language",
                $"Supported languages are {string.Join(", ", Translation.Supported)}."));

        // The same ceilings as the profile itself, so a translation can never say more than the
        // original was allowed to.
        if (headline is { Length: > 120 })
            return Result<ProfileTranslation>.Fail(new Error("profile.headline", "Headline exceeds 120 characters."));
        if (bio is { Length: > 2000 })
            return Result<ProfileTranslation>.Fail(new Error("profile.bio", "Bio exceeds 2000 characters."));
        if (availabilityNote is { Length: > 140 })
            return Result<ProfileTranslation>.Fail(new Error("profile.availability_note",
                "Availability note exceeds 140 characters."));
        if (Trimmed(location) is { Length: > 80 })
            return Result<ProfileTranslation>.Fail(new Error("profile.location", "Location exceeds 80 characters."));
        if (Trimmed(responseTime) is { Length: > Profile.MaxResponseTime })
            return Result<ProfileTranslation>.Fail(new Error("profile.response_time",
                $"How soon you answer is at most {Profile.MaxResponseTime} characters."));

        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, title) in sectionTitles ?? new Dictionary<string, string>())
        {
            if (string.IsNullOrWhiteSpace(key)) continue;
            if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > MaxSectionTitle)
                return Result<ProfileTranslation>.Fail(new Error("translation.section_title",
                    $"A section title is required (max {MaxSectionTitle} chars)."));
            titles[key.Trim()] = title.Trim();
        }
        if (titles.Count > MaxSectionTitles)
            return Result<ProfileTranslation>.Fail(new Error("translation.section_titles",
                $"At most {MaxSectionTitles} section titles."));

        // A face's words: as long as the face's own may be; a face with nothing in it is dropped.
        var faceWords = new Dictionary<string, FaceTranslation>(StringComparer.Ordinal);
        foreach (var (slug, words) in faces ?? new Dictionary<string, FaceTranslation>())
        {
            if (string.IsNullOrWhiteSpace(slug) || words is null) continue;
            var faceHeadline = Trimmed(words.Headline);
            var faceBio = Trimmed(words.Bio);
            if (faceHeadline is { Length: > Profession.MaxHeadline } || faceBio is { Length: > Profession.MaxBio })
                return Result<ProfileTranslation>.Fail(new Error("translation.face",
                    $"A face's headline is at most {Profession.MaxHeadline} characters and its bio at most {Profession.MaxBio}."));
            if (faceHeadline is null && faceBio is null) continue;
            faceWords[slug.Trim()] = new FaceTranslation(faceHeadline, faceBio);
        }
        if (faceWords.Count > MaxFaces)
            return Result<ProfileTranslation>.Fail(new Error("translation.faces", $"At most {MaxFaces} faces."));

        var empty = string.IsNullOrWhiteSpace(headline) && string.IsNullOrWhiteSpace(bio)
                    && string.IsNullOrWhiteSpace(availabilityNote) && string.IsNullOrWhiteSpace(responseTime)
                    && string.IsNullOrWhiteSpace(location) && titles.Count == 0 && faceWords.Count == 0;
        if (empty)
            return Result<ProfileTranslation>.Fail(new Error("translation.empty",
                "A translation has to say something: a headline, a bio, a note, a section title or a face's words."));

        return Result<ProfileTranslation>.Ok(new ProfileTranslation(
            code, Trimmed(headline), Trimmed(bio), Trimmed(availabilityNote), titles)
        {
            Faces = faceWords,
            ResponseTime = Trimmed(responseTime),
            Location = Trimmed(location),
        });
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>A face's headline and bio in another language; either may be left to the original.</summary>
public sealed record FaceTranslation(string? Headline, string? Bio);
