using System.Text;
using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Feedbacks;
using Folio.Application.Media;
using Folio.Application.Portfolios;
using Folio.Application.Site;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Media;
using Folio.Domain.Site;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// Video uploads that know how long they run, a new file behind an existing asset, the library's
/// usage counts, testimonials about one piece, the faces' labels and audiences, and the owner's
/// time zone on the public site.
/// </summary>
public static class MediaAndFacesUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();

        var owner = Some.User().WithEmail("media-owner@example.com").Build();
        var stranger = Some.User().WithEmail("media-stranger@example.com").Build();
        w.Users.Items[owner.Id] = owner;
        w.Users.Items[stranger.Id] = stranger;

        var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("media-faces").Published(w.Clock).Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;

        Check.Section("Media / a video upload knows how long it runs, or says why not");

        var storage = new ScriptedStorage();
        var upload = new UploadMediaAssetHandler(storage, w.Media, w.Users, w.Uow);

        storage.Next = new StoredFile("2026/10/silent.mp4", "video/mp4", 1_000, null, null);
        Check.Fails(await upload.Handle(new UploadMediaAssetCommand(owner.Id.Value, Stream.Null, "silent.mp4", null), default),
            "media.video_unreadable", "a video whose running time the file does not give is refused in those words");
        Check.True(storage.Deleted.Contains("2026/10/silent.mp4"), "and its bytes are not left behind");

        storage.Next = new StoredFile("2026/10/reel.mp4", "video/mp4", 2_000_000, 1080, 1920, 12_500);
        var reel = await upload.Handle(new UploadMediaAssetCommand(owner.Id.Value, Stream.Null, "reel.mp4", null), default);
        Check.True(reel.IsSuccess && reel.Value is { Kind: "Video", DurationMs: 12_500, Width: 1080, Height: 1920, ContentType: "video/mp4" },
            $"a video the file describes is kept with its running time and frame ({(reel.IsFailure ? reel.Error.Code : "ok")})");

        Check.Section("Media / a new file behind the same asset");

        var cover = MediaAsset.Create(owner.Id, MediaKind.Image, "2026/09/cover.png", "The cover", 1200, 630).Value;
        cover.ReplaceVariants(new[] { MediaVariant.Create(MediaVariantFormat.WebP, 640, "2026/09/cover-640.webp", 9_000).Value });
        w.Media.Items[cover.Id] = cover;

        var replace = new ReplaceMediaFileHandler(storage, w.Media, w.Uow);
        storage.Next = new StoredFile("2026/10/cover.png", "image/png", 70_000, 2400, 1260);
        Check.Fails(await replace.Handle(new ReplaceMediaFileCommand(stranger.Id.Value, cover.Id.Value, Stream.Null, "x.png"), default),
            "media.not_found", "somebody else's asset is not found");

        storage.Deleted.Clear();
        var replaced = await replace.Handle(new ReplaceMediaFileCommand(owner.Id.Value, cover.Id.Value, Stream.Null, "cover.png"), default);
        Check.True(replaced.IsSuccess && replaced.Value.Id == cover.Id.Value && replaced.Value.StorageKey == "2026/10/cover.png"
                   && replaced.Value.AltText == "The cover" && replaced.Value.Width == 2400,
            "the asset keeps its id and alt text, and serves the new file");
        Check.True(storage.Deleted.SetEquals(new[] { "2026/09/cover.png", "2026/09/cover-640.webp" }),
            "the old file and its renditions are deleted once the new one is saved");

        storage.Next = new StoredFile("2026/10/wrong.mp4", "video/mp4", 9_000, 640, 360, 3_000);
        storage.Deleted.Clear();
        Check.Fails(await replace.Handle(new ReplaceMediaFileCommand(owner.Id.Value, cover.Id.Value, Stream.Null, "wrong.mp4"), default),
            "media.kind_mismatch", "a picture is not replaced by a clip");
        Check.True(storage.Deleted.SetEquals(new[] { "2026/10/wrong.mp4" }) && cover.StorageKey == "2026/10/cover.png",
            "the refused file is removed and the asset is untouched");

        // The old file held open by something else - being served, being resized - when its turn
        // to go came. The replace has already happened; it answered 500 all the same (API sweep).
        storage.Next = new StoredFile("2026/10/cover-2.png", "image/png", 71_000, 2400, 1260);
        storage.Deleted.Clear();
        storage.Locked.Add("2026/10/cover.png");
        var held = await replace.Handle(new ReplaceMediaFileCommand(owner.Id.Value, cover.Id.Value, Stream.Null, "cover-2.png"), default);
        Check.True(held.IsSuccess && held.Value.StorageKey == "2026/10/cover-2.png",
            $"an old file another process holds open does not undo or fail a replace that happened ({(held.IsFailure ? held.Error.Code : "ok")})");
        storage.Locked.Clear();

        Check.Section("Media / the library says how many places use each asset");

        w.Guard.Usages[(ReferencedResource.Media, cover.Id.Value)] = 3;
        var library = await new ListMediaAssetsHandler(w.Media, w.Users, w.Guard).Handle(
            new ListMediaAssetsQuery(owner.Id.Value, null, null, null), default);
        Check.True(library.IsSuccess && library.Value.Items.Single(m => m.Id == cover.Id.Value).Usages == 3
                   && library.Value.Items.Single(m => m.Id == reel.Value.Id).Usages == 0,
            "each row carries its usage count, zero meaning safe to delete");

        Check.Section("Media / subtitles and a poster on a video");

        var clip = MediaAsset.Create(owner.Id, MediaKind.Video, "2026/10/clip.mp4", null, durationMs: 4_000).Value;
        w.Media.Items[clip.Id] = clip;
        var captions = new AddMediaCaptionsHandler(storage, w.Media, w.Uow);
        storage.Next = new StoredFile("2026/10/ka.vtt", "text/vtt", 120, null, null);
        Check.Fails(await captions.Handle(new AddMediaCaptionsCommand(owner.Id.Value, clip.Id.Value,
                new MemoryStream(Encoding.UTF8.GetBytes("1\n00:00.000 --> 00:01.000\nhello")), "ka", null), default),
            "media.captions_format", "a file that is not WebVTT is refused");
        Check.Fails(await captions.Handle(new AddMediaCaptionsCommand(owner.Id.Value, clip.Id.Value,
                new MemoryStream(new byte[AddMediaCaptionsHandler.MaxBytes + 1]), "ka", null), default),
            "media.captions_too_large", "a track over a megabyte is refused");
        Check.Fails(await captions.Handle(new AddMediaCaptionsCommand(owner.Id.Value, cover.Id.Value, Vtt(), "ka", null), default),
            "media.captions_kind", "an image takes no subtitles");
        var withKa = await captions.Handle(new AddMediaCaptionsCommand(owner.Id.Value, clip.Id.Value, Vtt(), "ka", "ქართული"), default);
        Check.True(withKa.IsSuccess && withKa.Value.Captions is [{ Language: "ka", Label: "ქართული", Url: "/media/2026/10/ka.vtt" }],
            $"a WebVTT track is stored and read back with its address ({(withKa.IsFailure ? withKa.Error.Code : "ok")})");
        storage.Next = new StoredFile("2026/10/ka-2.vtt", "text/vtt", 120, null, null);
        Check.Ok(await captions.Handle(new AddMediaCaptionsCommand(owner.Id.Value, clip.Id.Value, Vtt(), "ka", null), default),
            "the same language again replaces");
        Check.True(storage.Deleted.Contains("2026/10/ka.vtt") && clip.Captions.Count == 1, "and the old file is deleted");
        var removeCaptions = new RemoveMediaCaptionsHandler(storage, w.Media, w.Uow);
        Check.Fails(await removeCaptions.Handle(new RemoveMediaCaptionsCommand(owner.Id.Value, clip.Id.Value, "en"), default),
            "media.captions_not_found", "a language the video has not got");
        Check.Ok(await removeCaptions.Handle(new RemoveMediaCaptionsCommand(owner.Id.Value, clip.Id.Value, "ka"), default), "a track is removed");
        Check.True(storage.Deleted.Contains("2026/10/ka-2.vtt") && clip.Captions.Count == 0, "with its file");

        var poster = new SetMediaPosterHandler(w.Media, w.Uow);
        Check.Fails(await poster.Handle(new SetMediaPosterCommand(owner.Id.Value, clip.Id.Value, Guid.NewGuid()), default),
            "media.not_found", "a poster the library does not hold");
        Check.Fails(await poster.Handle(new SetMediaPosterCommand(owner.Id.Value, clip.Id.Value, clip.Id.Value), default),
            "media.poster_image", "a poster must be an image");
        Check.Fails(await poster.Handle(new SetMediaPosterCommand(owner.Id.Value, cover.Id.Value, cover.Id.Value), default),
            "media.poster_kind", "an image takes no poster");
        Check.Ok(await poster.Handle(new SetMediaPosterCommand(owner.Id.Value, clip.Id.Value, cover.Id.Value), default),
            "a still becomes the video's poster");
        Check.True(clip.Poster == cover.Id, "and the video keeps it");
        var refs = await MediaRefs.Resolve(w.Media, new HashSet<MediaId> { clip.Id }, default);
        Check.True(refs.Count == 1 && refs[0].PosterUrl == "/media/" + cover.StorageKey,
            "a public reference carries the poster's address, resolved from the library in a second read");

        Check.Section("Feedback / the testimonials about one piece");

        var piece = Some.WorkItem().In(portfolio.Id).At("piece-with-praise").Published(w.Clock).Build();
        w.Work.Items[piece.Id] = piece;
        var author = Author.Create("Nino", EmailAddress.Create("nino@example.com").Value).Value;
        var open = FeedbackPolicy.Default with { RequiresApproval = false };

        var about = Feedback.Submit(portfolio.Id, open, FeedbackTarget.ForWorkItem(piece.Id), FeedbackKind.Testimonial,
            author, Rating.Create(5).Value, FeedbackBody.Create("The shader work here is careful.").Value, w.Clock, true).Value;
        var general = Feedback.Submit(portfolio.Id, open, FeedbackTarget.ForPortfolio(), FeedbackKind.Testimonial,
            author, Rating.Create(5).Value, FeedbackBody.Create("A pleasure to work with, every time.").Value, w.Clock, true).Value;
        w.Feedback.Items[about.Id] = about;
        w.Feedback.Items[general.Id] = general;

        var published = new ListPublishedFeedbackHandler(w.Feedback, w.Portfolios);
        var narrowed = await published.Handle(new ListPublishedFeedbackQuery("media-faces", null, null, piece.Id.Value), default);
        Check.True(narrowed.IsSuccess && narrowed.Value.Items.Select(f => f.Id).SequenceEqual(new[] { about.Id.Value }),
            "?workItemId= answers only the feedback about that piece");
        Check.True((await published.Handle(new ListPublishedFeedbackQuery("media-faces", null, null), default)).Value.TotalCount == 2,
            "and without it, everything published");

        Check.Section("Portfolio / faces with a short label and an audience");

        var practice = Folio.Domain.Taxonomy.Discipline.Create("Code", Slug.Create("code").Value, 0).Value;
        w.Disciplines.Add(practice);
        var faces = new ReplacePortfolioProfessionsHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Disciplines, w.Clock);

        Check.Fails(await faces.Handle(new ReplacePortfolioProfessionsCommand(owner.Id.Value, portfolio.Id.Value, new[]
            {
                new ProfessionDto("engineer", "Backend engineer", null, new[] { practice.Id.Value }, true, "Backend", "Astronaut"),
            }), default),
            "profession.lens", "an audience that is not one is refused");
        Check.Ok(await faces.Handle(new ReplacePortfolioProfessionsCommand(owner.Id.Value, portfolio.Id.Value, new[]
            {
                new ProfessionDto("engineer", "Backend engineer", null, new[] { practice.Id.Value }, true, "Backend", "Engineer"),
            }), default),
            "a face is saved with its short label and audience");

        var publicPortfolio = PortfolioProjection.ToPublic(portfolio);
        Check.True(publicPortfolio.Professions.Single() is { ShortLabel: "Backend", Lens: "Engineer" },
            "and the public read returns both");

        Check.Section("CV / speaks as the face the reader is viewing as");

        var film = Folio.Domain.Taxonomy.Discipline.Create("Film", Slug.Create("film").Value, 1).Value;
        w.Disciplines.Add(film);
        Check.Ok(await faces.Handle(new ReplacePortfolioProfessionsCommand(owner.Id.Value, portfolio.Id.Value, new[]
            {
                new ProfessionDto("engineer", "Backend engineer", "Builds backends that explain themselves",
                    new[] { practice.Id.Value }, true, "Backend", "Engineer", "The backend face's own words."),
            }), default),
            "the face has its own headline and bio");
        var history = new ReplacePortfolioExperienceHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await history.Handle(new ReplacePortfolioExperienceCommand(owner.Id.Value, portfolio.Id.Value, new[]
            {
                new ExperienceDto("Backend Engineer", "Lumen Studio", new DateOnly(2023, 1, 1), null, "FullTime", null,
                    Array.Empty<string>(), null, new[] { practice.Id.Value }),
                new ExperienceDto("Editor", "Lumen Studio", new DateOnly(2022, 1, 1), null, "PartTime", null,
                    Array.Empty<string>(), null, new[] { film.Id.Value }),
                new ExperienceDto("Intern", "Tbilisi Software", new DateOnly(2020, 1, 1), new DateOnly(2021, 1, 1), "Internship", null,
                    Array.Empty<string>(), null),
            }), default),
            "three roles: one in code, one in film, one that names no practice");

        var cv = new Folio.Application.Cv.GetCvHandler(w.Portfolios, w.Work, w.Technologies, w.Disciplines);
        var asFace = await cv.Handle(new Folio.Application.Cv.GetCvQuery("media-faces", "Recruiter", null, null, "engineer"), default);
        Check.True(!asFace.IsFailure && asFace.Value.Headline == "Builds backends that explain themselves"
                && asFace.Value.Summary == "The backend face's own words."
                && asFace.Value.Experience.Select(e => e.Role).SequenceEqual(new[] { "Backend Engineer", "Intern" })
                && asFace.Value.Projects.All(pr => pr.Disciplines is not { Count: > 0 } ds || ds.Contains("Code")),
            "as a face, the CV says the face's headline and bio and keeps the history About keeps: its practice's and the unattributed");
        var whole = await cv.Handle(new Folio.Application.Cv.GetCvQuery("media-faces", "Recruiter"), default);
        Check.True(!whole.IsFailure && whole.Value.Experience.Count == 3 && whole.Value.Summary != "The backend face's own words.",
            "without a face, the whole history and the profile's own words");
        var unknown = await cv.Handle(new Folio.Application.Cv.GetCvQuery("media-faces", "Recruiter", null, null, "astronaut"), default);
        Check.True(!unknown.IsFailure && unknown.Value.Experience.Count == 3, "a face the portfolio does not have is no face");

        Check.Section("Site / the owner's time zone on the public site");

        var settings = SiteSettings.Create(portfolio.Id, "Media and faces").Value;
        settings.SetTimeZone("Asia/Tbilisi");
        w.Settings.Add(settings);
        var site = await new GetPublicSiteHandler(w.Settings, w.Portfolios, w.Media, new NoCheck(), new NoChannels())
            .Handle(new GetPublicSiteQuery("media-faces"), default);
        Check.True(site.IsSuccess && site.Value.TimeZone == "Asia/Tbilisi",
            "the public site says the owner's time zone, so the header can show their local time");
    }

    private static MemoryStream Vtt() => new(Encoding.UTF8.GetBytes("WEBVTT\n\n00:00.000 --> 00:01.000\nგამარჯობა\n"));

    private sealed class ScriptedStorage : IMediaStorage
    {
        public StoredFile Next { get; set; } = new("x.png", "image/png", 1, 1, 1);
        public HashSet<string> Deleted { get; } = new(StringComparer.Ordinal);
        /// <summary>Files another process holds open: deleting one throws, as Windows does.</summary>
        public HashSet<string> Locked { get; } = new(StringComparer.Ordinal);

        public Task<Result<StoredFile>> Save(Stream content, string fileName, CancellationToken ct) =>
            Task.FromResult(Result<StoredFile>.Ok(Next));

        public Task<Stream?> Open(string storageKey, CancellationToken ct) => Task.FromResult<Stream?>(null);

        public Task Delete(string storageKey, CancellationToken ct)
        {
            if (Locked.Contains(storageKey))
                throw new IOException($"The process cannot access the file '{storageKey}' because it is being used by another process.");
            Deleted.Add(storageKey);
            return Task.CompletedTask;
        }
    }

    private sealed class NoCheck : ITurnstileVerifier
    {
        public bool IsEnabled => false;
        public string? SiteKey => null;
        public Task<bool> Verify(string? token, CancellationToken ct) => Task.FromResult(true);
    }

    private sealed class NoChannels : IIntegrationStatus
    {
        public IntegrationsDto Read() => new(Array.Empty<ChannelStatusDto>(), false, false, null);
    }
}
