using System.Text.RegularExpressions;
using Folio.Domain.Common;
using Folio.Domain.Composition;

namespace Folio.Domain.Work.Facets;

/// <summary>What somebody else contributed, and under what terms.</summary>
public enum CreditRole { Music, Voice, Sound, Colour, Edit, Vfx, Camera, Writing, Other }

/// <summary>
/// One credit on a film.
///
/// <para>Attribution on licensed music is a legal obligation, not a courtesy: most libraries
/// require the credit line as a condition of the licence, and a portfolio that drops it is in
/// breach rather than merely impolite. That is why <see cref="Attribution"/> exists beside the
/// name - the required wording is rarely the person's name.</para>
/// </summary>
public sealed record Credit
{
    public const int MaxName = 120;
    public const int MaxAttribution = 300;

    private Credit(CreditRole role, string name, string? attribution, WebUrl? url)
    {
        Role = role;
        Name = name;
        Attribution = attribution;
        Url = url;
    }

    public CreditRole Role { get; }
    public string Name { get; }

    /// <summary>The wording a licence requires, when it requires particular wording.</summary>
    public string? Attribution { get; }

    public WebUrl? Url { get; }

    public static Result<Credit> Create(
        CreditRole role, string name, string? attribution = null, WebUrl? url = null)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > MaxName)
            return Result<Credit>.Fail(new Error("credit.name", $"A credit needs a name (max {MaxName} chars)."));
        if (attribution is not null && attribution.Trim().Length > MaxAttribution)
            return Result<Credit>.Fail(new Error("credit.attribution",
                $"Attribution is at most {MaxAttribution} chars."));

        return Result<Credit>.Ok(new Credit(role, name.Trim(),
            string.IsNullOrWhiteSpace(attribution) ? null : attribution.Trim(), url));
    }
}

/// <summary>
/// What kind of film this is. A trailer, an ad and a documentary are watched with different
/// expectations of length, pacing and authorship, so the format is stated rather than guessed
/// from the runtime.
/// </summary>
public enum FilmFormat { ShortFilm, Ad, MusicVideo, Documentary, Trailer, Explainer, Titles }

/// <summary>
/// What a film audience asks about a piece of video work: what it is, which part of it was
/// yours, how long it runs, and where it can be watched.
///
/// <para>ADR-9 decided that film is not served from here. A two-minute cut at 1080p is around
/// 130 MB, and self-hosting it means transcoding, HLS and a player, so the finished piece lives
/// on YouTube or Vimeo and <see cref="ExternalUrl"/> is the way to it. <see cref="Video"/> stays
/// beside it for the clip small enough to hold locally, which is why there are two fields and
/// not one.</para>
///
/// <para>Both may be absent. Work that is still being cut has no link to give and no file to
/// show, and it is still a record worth keeping, so an empty facet is accepted rather than
/// treated as an unfinished form.</para>
/// </summary>
public sealed record FilmFacet : WorkFacet
{
    public const int MaxClientName = 120;
    public const int MaxTools = 20;
    public const int MaxLanguageTag = 20;
    public const int MaxCredits = 30;
    public const int MaxSubtitles = 6;

    private const string LanguageTagPattern = "^[A-Za-z]{2,3}(-[A-Za-z0-9]{2,8})*$";

    private FilmFacet(
        MediaId? video, MediaId? poster, TimeSpan? duration, FilmFormat format,
        ProductionRole role, ClientRef? client, IReadOnlyList<ToolId> tools,
        AspectRatio? aspect, string? spokenLanguage, IReadOnlyList<string> subtitles,
        WebUrl? externalUrl,
        IReadOnlyList<Credit> credits)
    {
        Video = video;
        Poster = poster;
        Duration = duration;
        Format = format;
        Role = role;
        Client = client;
        Tools = tools;
        Aspect = aspect;
        SpokenLanguage = spokenLanguage;
        Subtitles = subtitles;
        ExternalUrl = externalUrl;
        Credits = credits;
    }

    public override FacetKind Kind => FacetKind.Film;

    public MediaId? Video { get; }
    public MediaId? Poster { get; }
    public TimeSpan? Duration { get; }
    public FilmFormat Format { get; }
    public ProductionRole Role { get; }
    public ClientRef? Client { get; }
    public IReadOnlyList<ToolId> Tools { get; private init; }

    /// <summary>The same facet with one tool swapped for another, for a taxonomy merge.</summary>
    public FilmFacet WithTool(ToolId from, ToolId into) =>
        Tools.Contains(from) ? this with { Tools = Repoint.Ids(Tools, from, into) } : this;

    public AspectRatio? Aspect { get; }
    public string? SpokenLanguage { get; }
    public IReadOnlyList<string> Subtitles { get; }
    public WebUrl? ExternalUrl { get; }

    /// <summary>
    /// Who else worked on it. Empty is honest for solo work; missing on collaborative work is
    /// not, and on licensed material it is a breach of the licence.
    /// </summary>
    public IReadOnlyList<Credit> Credits { get; }

    public static Result<FilmFacet> Create(
        FilmFormat format,
        ProductionRole role,
        MediaId? video = null,
        MediaId? poster = null,
        TimeSpan? duration = null,
        ClientRef? client = null,
        IReadOnlyList<ToolId>? tools = null,
        AspectRatio? aspect = null,
        string? spokenLanguage = null,
        IReadOnlyList<string>? subtitles = null,
        WebUrl? externalUrl = null,
        IReadOnlyList<Credit>? credits = null)
    {
        if (duration is { } runtime && runtime <= TimeSpan.Zero)
            return Fail(new Error("facet.duration", "Duration must be greater than zero."));

        // Duration and Video stand or fall together. A video whose length is unknown cannot be
        // published as a VideoObject, which is the markup a search engine reads before it will
        // show the work as video at all.
        if (video is not null && duration is null)
            return Fail(new Error("facet.duration_required", "A video requires its duration."));

        // The other direction guards against a runtime measuring nothing. "Nothing" has to mean
        // neither a local video nor an external one: ADR-9 puts film on YouTube or Vimeo, so the
        // ordinary case here carries an ExternalUrl and no Video at all, and refusing its runtime
        // would refuse it for almost every film in the portfolio - including for the VideoObject
        // markup that the runtime exists to feed.
        if (duration is not null && video is null && externalUrl is null)
            return Fail(new Error("facet.duration_orphan", "A duration with nothing to measure."));

        // ClientRef validates nothing itself, by design: what counts as a client name is the
        // caller's question. The cap is ours, because the name is rendered on a credit line.
        // A blank name is absence, not error - the same reading every other optional string on
        // this facet gets, and the caller who passes one has said nothing rather than said wrong.
        var named = client is null || string.IsNullOrWhiteSpace(client.Name)
            ? null
            : new ClientRef(client.Name.Trim());

        if (named is not null && named.Name.Length > MaxClientName)
            return Fail(new Error("facet.client_name",
                $"Client name is at most {MaxClientName} chars."));

        var toolIds = tools ?? Array.Empty<ToolId>();
        if (toolIds.Count > MaxTools)
            return Fail(new Error("facet.tools", $"At most {MaxTools} tools."));
        if (toolIds.Distinct().Count() != toolIds.Count)
            return Fail(new Error("facet.tools_duplicate", "Tools must be unique."));

        var spoken = Clean(spokenLanguage);
        if (spoken is not null && !IsLanguageTag(spoken))
            return Fail(new Error("facet.spoken_language",
                $"Spoken language must be a BCP-47 tag of at most {MaxLanguageTag} chars."));

        var subtitleTags = (subtitles ?? Array.Empty<string>())
            .Select(tag => tag.Trim())
            .ToList();
        if (subtitleTags.Count > MaxSubtitles)
            return Fail(new Error("facet.subtitles", $"At most {MaxSubtitles} subtitle tracks."));
        foreach (var tag in subtitleTags)
        {
            if (!IsLanguageTag(tag))
                return Fail(new Error("facet.subtitle_language",
                    $"Each subtitle track must be a BCP-47 tag of at most {MaxLanguageTag} chars."));
        }

        // Tags are compared without case, because a player offered "en" and "EN" shows the
        // viewer the same track twice.
        if (subtitleTags.Distinct(StringComparer.OrdinalIgnoreCase).Count() != subtitleTags.Count)
            return Fail(new Error("facet.subtitles_duplicate", "Subtitle languages must be unique."));

        var creditList = credits ?? Array.Empty<Credit>();
        if (creditList.Count > MaxCredits)
            return Fail(new Error("facet.credits", $"At most {MaxCredits} credits."));

        // One person can hold two roles on a small production, so the pair is what must not
        // repeat rather than the name: the same person credited twice for music is a mistake.
        if (creditList.Select(c => (c.Role, c.Name)).Distinct().Count() != creditList.Count)
            return Fail(new Error("facet.credits_duplicate", "The same name in the same role, once."));

        return Result<FilmFacet>.Ok(new FilmFacet(
            video, poster, duration, format, role,
            named,
            toolIds.ToList(), aspect, spoken, subtitleTags, externalUrl, creditList.ToList()));
    }

    private static Result<FilmFacet> Fail(Error error) => Result<FilmFacet>.Fail(error);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// BCP-47 is checked loosely on purpose. The registry is long and it changes, and refusing a
    /// valid but unusual tag costs more than it saves. What the check has to keep out is free
    /// text in a field a player reads as a language.
    /// </summary>
    private static bool IsLanguageTag(string tag) =>
        tag.Length is > 0 and <= MaxLanguageTag && Regex.IsMatch(tag, LanguageTagPattern);
}
