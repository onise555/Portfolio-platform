using Folio.Application.Sharing;
using Folio.Domain.Common;
using Folio.Domain.Media;
using Folio.Domain.Portfolios;
using Folio.Domain.Sharing;
using Folio.Domain.Work;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// Share links, the gaps a screen audit found: a link scoped to a piece that is not the
/// portfolio's, proof under a skill naming a piece the link hides, a status the page server can
/// ask without counting a view, and a draft preview that is not one of the links the owner sent.
/// </summary>
public static class SharingGapUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();

        var owner = Some.User().WithEmail("sharing-owner@example.com").Build();
        var stranger = Some.User().WithEmail("sharing-stranger@example.com").Build();
        w.Users.Items[owner.Id] = owner;
        w.Users.Items[stranger.Id] = stranger;

        var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("sharing").Published(w.Clock).Build();
        var other = Some.Portfolio().OwnedBy(stranger.Id).At("sharing-other").Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;
        w.Portfolios.Items[other.Id] = other;

        var games = DisciplineId.New();
        var film = DisciplineId.New();

        var shown = Some.WorkItem().In(portfolio.Id).At("shown-piece").Titled("Shown piece").Under(games).Published(w.Clock).Build();
        var hidden = Some.WorkItem().In(portfolio.Id).At("hidden-piece").Titled("Hidden piece").Under(film).Published(w.Clock).Build();
        var draft = Some.WorkItem().In(portfolio.Id).At("draft-piece").Titled("Draft piece").Under(games).Build();
        var theirs = Some.WorkItem().In(other.Id).At("their-piece").Under(games).Build();
        foreach (var item in new[] { shown, hidden, draft, theirs }) w.Work.Items[item.Id] = item;

        Check.Section("Sharing / a link scoped to a piece that is not the portfolio's");

        var create = new CreateShareLinkHandler(w.Portfolios, w.Links, w.Disciplines, w.Work, w.Uow, w.Clock);
        Check.Fails(await create.Handle(new CreateShareLinkCommand(owner.Id.Value, portfolio.Id.Value, "Scoped",
                w.Clock.UtcNow.AddDays(3), Array.Empty<Guid>(), null, "None", ScopedTo: theirs.Id.Value), default),
            "sharelink.scope_unknown", "a link cannot be scoped to somebody else's piece");
        Check.Fails(await create.Handle(new CreateShareLinkCommand(owner.Id.Value, portfolio.Id.Value, "Scoped",
                w.Clock.UtcNow.AddDays(3), Array.Empty<Guid>(), null, "None", ScopedTo: Guid.NewGuid()), default),
            "sharelink.scope_unknown", "nor to a piece that does not exist");
        Check.Ok(await create.Handle(new CreateShareLinkCommand(owner.Id.Value, portfolio.Id.Value, "Scoped",
                w.Clock.UtcNow.AddDays(3), Array.Empty<Guid>(), null, "None", ScopedTo: shown.Id.Value), default),
            "and is scoped to one of its own");

        Check.Section("Sharing / proof under a skill names only what the link opens");

        portfolio.ReplaceSkillEmphases(new[]
        {
            SkillEmphasis.Create(TechnologyId.New(), SkillTier.Primary, disciplines: new[] { games },
                evidence: new[] { shown.Id, hidden.Id }).Value,
        }, w.Clock);

        var gamesOnly = await create.Handle(new CreateShareLinkCommand(owner.Id.Value, portfolio.Id.Value, "Games only",
            w.Clock.UtcNow.AddDays(3), Array.Empty<Guid>(), null, "None", Disciplines: new[] { games.Value }), default);
        var profile = await new PreviewProfileHandler(w.Links, w.Portfolios, w.Work, w.Technologies, w.Media, w.Clock)
            .Handle(new PreviewProfileQuery(gamesOnly.Value.Token), default);
        var skill = profile.Value.Skills.Single();
        Check.True(skill.Evidence!.SequenceEqual(new[] { shown.Id.Value }),
            "the ids under the skill are trimmed to the pieces the link opens");
        Check.True(skill.EvidenceWork is { Count: 1 } refs && refs[0].Title == "Shown piece",
            "and so is the resolved list a reader sees, which used to name the hidden piece by title");

        Check.Section("Sharing / a draft preview, which is not a link anybody was sent");

        var preview = new CreateDraftPreviewHandler(w.Work, w.Portfolios, w.Links, w.Uow, w.Clock);
        Check.Fails(await preview.Handle(new CreateDraftPreviewCommand(stranger.Id.Value, draft.Id.Value), default),
            "portfolio.forbidden", "only the owner previews their own draft");
        var made = await preview.Handle(new CreateDraftPreviewCommand(owner.Id.Value, draft.Id.Value), default);
        Check.True(made.IsSuccess && made.Value.Url == $"/s/{made.Value.Token}"
                   && made.Value.ExpiresAt == w.Clock.UtcNow.Add(ShareLink.PreviewLifetime),
            "a preview is a token, its address and a day to use it");

        var picture = MediaAsset.Create(owner.Id, MediaKind.Image, "2026/10/draft-cover.png", "The draft's cover", 1200, 900).Value;
        w.Media.Items[picture.Id] = picture;
        draft.SetCover(picture.Id);

        var opened = await new PreviewPortfolioHandler(w.Links, w.Portfolios, w.Work, w.Media, w.Technologies, w.Clock)
            .Handle(new PreviewPortfolioQuery(made.Value.Token), default);
        Check.True(opened.IsSuccess && opened.Value.Select(c => c.Id).SequenceEqual(new[] { draft.Id.Value }),
            "the public share route opens it, on the one draft and nothing else");
        Check.True(opened.Value.Single().CoverImage is { } shownCover && shownCover.Id == picture.Id.Value && shownCover.StorageKey.Length > 0,
            "with its cover resolved, as the site's own list sends it - the share page drew every piece blank from an id");

        Check.Section("Sharing / the page a link opens, with its pictures and in the reader's language");

        var face = MediaAsset.Create(owner.Id, MediaKind.Image, "2026/10/face.png", "The owner", 800, 1000).Value;
        w.Media.Items[face.Id] = face;
        Check.Ok(portfolio.UpdateProfile(Profile.Create(portfolio.Profile.FullName, "Engineer", null, face.Id).Value, w.Clock),
            "the owner has a portrait");
        Check.Ok(portfolio.SetProfileTranslation(ProfileTranslation.Create("ka", "ინჟინერი", null, null).Value, w.Clock),
            "and a Georgian headline");
        Check.Ok(draft.SetTranslation(Translation.Create("ka", "მონახაზი", "მოკლე აღწერა.").Value), "and the draft a Georgian title");

        var person = await new PreviewProfileHandler(w.Links, w.Portfolios, w.Work, w.Technologies, w.Media, w.Clock)
            .Handle(new PreviewProfileQuery(made.Value.Token, "ka"), default);
        Check.True(person.IsSuccess && person.Value.AvatarId == face.Id.Value && person.Value.Media.Any(m => m.Id == face.Id.Value),
            "the person a link opens carries the portrait itself - it named the id beside an empty media list, and the share page drew no face");
        Check.True(person.Value.Headline == "ინჟინერი", "and answers in the language asked for, as the public read does");

        var cards = await new PreviewPortfolioHandler(w.Links, w.Portfolios, w.Work, w.Media, w.Technologies, w.Clock)
            .Handle(new PreviewPortfolioQuery(made.Value.Token, "ka"), default);
        Check.True(cards.IsSuccess && cards.Value.Single() is { Title: "მონახაზი", PrimaryLanguage: "ka", LeadMedia.Kind: "Image" },
            "the cards answer in it too, each with the lead the public list gives a card");

        var piece = await new PreviewWorkItemHandler(w.Links, w.Portfolios, w.Work, w.Media, w.Clock)
            .Handle(new PreviewWorkItemQuery(made.Value.Token, "draft-piece", "ka"), default);
        Check.True(piece.IsSuccess && piece.Value.Title == "მონახაზი" && piece.Value.Media.Any(m => m.Id == picture.Id.Value),
            "and the piece itself, with the pictures it names - a shared case study drew its cover as an empty frame");

        var listed = await new ListShareLinksHandler(w.Links, w.Portfolios, w.Clock)
            .Handle(new ListShareLinksQuery(owner.Id.Value, portfolio.Id.Value), default);
        Check.True(listed.IsSuccess && listed.Value.All(l => l.Label != "Draft preview"),
            "and the owner's list of links they sent does not show it");

        Check.Section("Sharing / a status the page server can ask without counting a view");

        var status = new GetShareLinkStatusHandler(w.Links, w.Clock);
        var link = w.Links.Items.Values.Single(l => l.IsPreview);
        var viewsBefore = link.ViewCount;
        Check.True((await status.Handle(new GetShareLinkStatusQuery(made.Value.Token), default)).Value.Active,
            "a live token answers active");
        Check.True(link.ViewCount == viewsBefore, "and asking counted no view");
        Check.Fails(await status.Handle(new GetShareLinkStatusQuery("no-such-token"), default),
            "sharelink.not_found", "a token that never existed is not found");

        w.Clock.Advance(ShareLink.PreviewLifetime + TimeSpan.FromMinutes(1));
        Check.Fails(await status.Handle(new GetShareLinkStatusQuery(made.Value.Token), default),
            "sharelink.inactive", "and a lapsed one is gone, which the page server answers as 410");
    }
}
