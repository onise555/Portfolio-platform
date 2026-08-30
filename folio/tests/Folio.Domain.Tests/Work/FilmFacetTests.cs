using Folio.Domain.Common;
using Folio.Domain.Composition;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;
using Folio.TestKit;

namespace Folio.Domain.Tests;

public static class FilmFacetTests
{
    public static void Run()
    {
        Check.Section("Facets / film");
        DurationRules();
        CreditRules();
        LanguageRules();
        FullyDescribed();
    }

    private static void DurationRules()
    {
        var video = MediaId.New();
        var runtime = TimeSpan.FromMinutes(2);

        // Nothing shot yet, nothing published yet, and still a record worth keeping.
        var empty = FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director);
        Check.Ok(empty, "a film with no video accepted");
        Check.True(empty.Value.Video is null, "an absent video is stored as absent");
        Check.True(empty.Value.Kind == FacetKind.Film, "a film facet reports its kind");
        Check.True(empty.Value.Tools.Count == 0 && empty.Value.Subtitles.Count == 0,
            "omitted collections become empty rather than null");

        Check.Fails(FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director,
                video: video, duration: TimeSpan.Zero),
            "facet.duration", "a film of zero length rejected");
        Check.Fails(FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director,
                video: video, duration: TimeSpan.FromSeconds(-1)),
            "facet.duration", "a negative duration rejected");

        // Required whenever there is a local video: without a runtime the file cannot be
        // described as a VideoObject.
        Check.Fails(FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director, video: video),
            "facet.duration_required", "a video with no duration rejected");
        Check.Ok(FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director,
                video: video, duration: runtime),
            "a video with its duration accepted");

        // A runtime needs something to measure, and under ADR-9 that something is usually not
        // here: the ordinary film carries an external URL and no local video at all.
        Check.Fails(FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director, duration: runtime),
            "facet.duration_orphan", "a duration measuring neither a local nor an external film rejected");
        Check.Ok(FilmFacet.Create(FilmFormat.ShortFilm, ProductionRole.Director,
                duration: runtime, externalUrl: WebUrl.Create("https://youtu.be/abc123").Value),
            "an externally hosted film records its runtime");
    }

    private static void CreditRules()
    {
        var tool = ToolId.New();

        // A blank name is absence, not error: the caller said nothing, not something wrong.
        var blank = FilmFacet.Create(FilmFormat.Ad, ProductionRole.Editor, client: new ClientRef("  "));
        Check.Ok(blank, "a blank client name is read as no client");
        Check.True(blank.Value.Client is null, "a blank client name is stored as null, not as an empty name");
        Check.Fails(FilmFacet.Create(FilmFormat.Ad, ProductionRole.Editor,
                client: new ClientRef(new string('c', 121))),
            "facet.client_name", "over-long client name rejected");
        Check.Ok(FilmFacet.Create(FilmFormat.Ad, ProductionRole.Editor,
                client: new ClientRef(new string('c', 120))),
            "a client name at the cap accepted");

        Check.Fails(FilmFacet.Create(FilmFormat.Ad, ProductionRole.Editor, tools: new[] { tool, tool }),
            "facet.tools_duplicate", "the same tool twice rejected");
        Check.Fails(FilmFacet.Create(FilmFormat.Ad, ProductionRole.Editor,
                tools: Enumerable.Range(0, 21).Select(_ => ToolId.New()).ToList()),
            "facet.tools", "more than twenty tools rejected");
        Check.Ok(FilmFacet.Create(FilmFormat.Ad, ProductionRole.Editor,
                tools: Enumerable.Range(0, 20).Select(_ => ToolId.New()).ToList()),
            "twenty tools accepted");

        var passed = new List<ToolId> { tool };
        var copied = FilmFacet.Create(FilmFormat.Ad, ProductionRole.Editor, tools: passed);
        passed.Add(ToolId.New());
        Check.True(copied.Value.Tools.Count == 1,
            "the tool list is copied, so a later change to the passed list does not reach it");
    }

    private static void LanguageRules()
    {
        Check.Fails(FilmFacet.Create(FilmFormat.Documentary, ProductionRole.Sound,
                spokenLanguage: "Georgian, mostly"),
            "facet.spoken_language", "free text in place of a language tag rejected");
        Check.Fails(FilmFacet.Create(FilmFormat.Documentary, ProductionRole.Sound, spokenLanguage: "e"),
            "facet.spoken_language", "a one-letter language tag rejected");
        Check.Fails(FilmFacet.Create(FilmFormat.Documentary, ProductionRole.Sound,
                spokenLanguage: "en-AAAAAAAA-BBBBBBBB-CC"),
            "facet.spoken_language", "a well-formed but over-long language tag rejected");
        Check.Ok(FilmFacet.Create(FilmFormat.Documentary, ProductionRole.Sound, spokenLanguage: "ka-GE"),
            "a BCP-47 spoken language accepted");

        var blank = FilmFacet.Create(FilmFormat.Documentary, ProductionRole.Sound, spokenLanguage: "   ");
        Check.Ok(blank, "a whitespace spoken language reads as absent");
        Check.True(blank.Value.SpokenLanguage is null,
            "a whitespace spoken language is stored as null, not as an empty string");

        Check.Fails(FilmFacet.Create(FilmFormat.Documentary, ProductionRole.Sound,
                subtitles: new[] { "en", "fr", "de", "ka", "es", "it", "pt" }),
            "facet.subtitles", "more than six subtitle tracks rejected");
        Check.Fails(FilmFacet.Create(FilmFormat.Documentary, ProductionRole.Sound,
                subtitles: new[] { "en", "english!" }),
            "facet.subtitle_language", "a subtitle track that is not a language tag rejected");

        // "en" and "EN" name one track, and a player offered both shows the viewer a duplicate.
        Check.Fails(FilmFacet.Create(FilmFormat.Documentary, ProductionRole.Sound,
                subtitles: new[] { "en", "EN" }),
            "facet.subtitles_duplicate", "the same subtitle language twice rejected");
        Check.Ok(FilmFacet.Create(FilmFormat.Documentary, ProductionRole.Sound,
                subtitles: new[] { "en", "fr", "de", "ka", "es", "pt-BR" }),
            "six distinct subtitle tracks accepted");
    }

    private static void FullyDescribed()
    {
        var video = MediaId.New();
        var poster = MediaId.New();
        var tool = ToolId.New();
        var runtime = TimeSpan.FromMinutes(3);
        var aspect = AspectRatio.Create(16, 9).Value;

        // ADR-9: the finished cut lives on Vimeo, and the local media is the clip beside it.
        var vimeo = WebUrl.Create("https://vimeo.com/906544321").Value;

        var film = FilmFacet.Create(
            FilmFormat.MusicVideo, ProductionRole.FullProduction,
            video: video, poster: poster, duration: runtime,
            client: new ClientRef("  Nikoloz Studio  "),
            tools: new[] { tool },
            aspect: aspect,
            spokenLanguage: " ka-GE ",
            subtitles: new[] { " en ", "fr" },
            externalUrl: vimeo);

        Check.Ok(film, "a fully described film facet accepted");
        Check.True(film.Value.Video == video && film.Value.Poster == poster,
            "video and poster survive Create");
        Check.True(film.Value.Duration == runtime, "the duration survives Create");
        Check.True(film.Value.Format == FilmFormat.MusicVideo
                   && film.Value.Role == ProductionRole.FullProduction,
            "format and role survive Create");
        Check.True(film.Value.Client!.Name == "Nikoloz Studio", "a client name is stored trimmed");
        Check.True(film.Value.Tools.Count == 1 && film.Value.Tools[0] == tool,
            "the tools survive Create");
        Check.True(film.Value.Aspect == aspect, "the aspect ratio survives Create");
        Check.True(film.Value.SpokenLanguage == "ka-GE", "the spoken language is stored trimmed");
        Check.True(film.Value.Subtitles.Count == 2 && film.Value.Subtitles[0] == "en",
            "subtitle tags are stored trimmed");
        Check.True(film.Value.ExternalUrl == vimeo, "the external url survives Create");
    }
}
