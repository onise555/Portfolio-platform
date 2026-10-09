using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Feedbacks;
using Folio.Application.Media;
using Folio.Application.Portfolios;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// The five things the model could do and nothing outside could reach.
///
/// <para>An audit of every public mutator on the domain against every call in the application
/// layer turned these up: a portfolio that could hold its own meta description and had no route
/// to set one, awards with a type and a column and no way in, five media fields the facet work
/// added and left unreachable, and consent that could only be given at submission when the
/// ordinary human route is a reply a week later.</para>
///
/// <para>A field the model has and the API cannot touch is worse than a missing field: it reads
/// as finished in the schema and in the tests, and is discovered only by someone trying to use
/// it.</para>
/// </summary>
public static class ReachabilityUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner)
    {
        Check.Section("Reachability");

        // Its own portfolio rather than the shared one: the engagement suite deletes that at the
        // end, so borrowing it would make this file's result depend on where it sits in the list.
        var create = new CreatePortfolioHandler(w.Portfolios, w.Uow);
        var portfolio = await create.Handle(new CreatePortfolioCommand(
            owner, "reachability", "Onise", "Fullstack Developer", "onise@example.com"), default);
        Check.Ok(portfolio, "a portfolio of its own to work on");

        var profile = new UpdatePortfolioProfileHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        await profile.Handle(new UpdatePortfolioProfileCommand(owner, portfolio.Value,
            "Onise", "Fullstack Developer", "Backend, games and film.", null, "Tbilisi",
            "OpenToWork", null), default);

        // Published, because the assertions below read the public projection - which is the only
        // place a missing field actually shows.
        var publish = new PublishPortfolioHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await publish.Handle(new PublishPortfolioCommand(owner, portfolio.Value), default),
            "published, so the public projection can be read");

        await PortfolioSeo(w, owner, portfolio.Value);
        await Awards(w, owner);
        await MediaDetail(w, owner);
        await LateConsent(w, owner, portfolio.Value);
    }

    private static async Task PortfolioSeo(TestWorld w, Guid owner, Guid portfolioId)
    {
        var seo = new UpdatePortfolioSeoHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);

        Check.Ok(await seo.Handle(new UpdatePortfolioSeoCommand(owner, portfolioId,
                "Onise Tsotskhalashvili", "Backend, games and film."), default),
            "a portfolio can state its own meta title and description");

        Check.Fails(await seo.Handle(new UpdatePortfolioSeoCommand(Guid.NewGuid(), portfolioId,
                "Not mine", null), default),
            "portfolio.forbidden", "a stranger cannot rewrite someone else's page title");

        var read = new GetPublicPortfolioHandler(w.Portfolios, w.Technologies, w.Redirects, w.Media, w.Work);
        var page = await read.Handle(new GetPublicPortfolioQuery("reachability"), default);
        Check.True(page.Value.Portfolio!.Seo.MetaTitle == "Onise Tsotskhalashvili",
            "and the value reaches the wire, which is the half that was missing");
    }

    private static async Task Awards(TestWorld w, Guid owner)
    {
        // Awards live on the work item: a jam placement is a fact about the game, not the person.
        var create = new Folio.Application.Work.CreateWorkItemHandler(w.Portfolios, w.Work, w.Uow);
        var portfolio = w.Portfolios.Items.Values.First(p => p.Slug.Value == "reachability");
        var item = await create.Handle(new Folio.Application.Work.CreateWorkItemCommand(
            owner, portfolio.Id.Value, "Ability Forge", "A twin-stick prototype.", "ability-forge",
            new DateOnly(2026, 1, 1), null, new[] { Guid.NewGuid() }), default);
        Check.Ok(item, "a work item to award");

        var awards = new Folio.Application.Work.ReplaceWorkItemAwardsHandler(w.Work, w.Portfolios, w.Uow);

        Check.Fails(await awards.Handle(new Folio.Application.Work.ReplaceWorkItemAwardsCommand(owner, item.Value, new[]
            {
                new AwardDto("Best Game", "  ", new DateOnly(2026, 4, 1), null, null)
            }), default),
            "award.fields", "an award with no issuer is an unverifiable claim");

        Check.Fails(await awards.Handle(new Folio.Application.Work.ReplaceWorkItemAwardsCommand(owner, item.Value, new[]
            {
                new AwardDto("Best Game", "Ludum Dare 57", new DateOnly(2026, 4, 1), null, "not a url")
            }), default),
            "url.invalid", "a malformed award link is refused before it is stored");

        Check.Ok(await awards.Handle(new Folio.Application.Work.ReplaceWorkItemAwardsCommand(owner, item.Value, new[]
            {
                new AwardDto("Honourable mention", "Ludum Dare 55", new DateOnly(2025, 4, 1), null, null),
                new AwardDto("Best Game", "Ludum Dare 57", new DateOnly(2026, 4, 1), "Out of 480.", null)
            }), default),
            "awards replaced");

        var read = new Folio.Application.Work.GetWorkItemByIdHandler(w.Work, w.Portfolios, w.Media);
        var dto = await read.Handle(new Folio.Application.Work.GetWorkItemByIdQuery(owner, item.Value), default);
        Check.True(dto.Value.Awards.Count == 2 && dto.Value.Awards[0].Title == "Best Game",
            "awards reach the wire, newest first");
    }

    private static async Task MediaDetail(TestWorld w, Guid owner)
    {
        var create = new CreateMediaAssetHandler(w.Media, w.Users, w.Uow);
        var asset = await create.Handle(new CreateMediaAssetCommand(
            owner, "Image", "covers/reachability.png", "A cover", 1200, 630), default);
        Check.Ok(asset, "an image to work on");

        var framing = new SetMediaFramingHandler(w.Media, w.Uow);

        // Half a focal point cannot be cropped to, which is why the pair is validated together.
        Check.Fails(await framing.Handle(new SetMediaFramingCommand(owner, asset.Value, 0.5m, null, null), default),
            "media.focal", "one axis without the other is refused");
        Check.Fails(await framing.Handle(new SetMediaFramingCommand(owner, asset.Value, 1.5m, 0.5m, null), default),
            "media.focal", "a focal point outside the image is refused");
        Check.Ok(await framing.Handle(new SetMediaFramingCommand(owner, asset.Value, 0.5m, 0.25m, "LEHV6n"), default),
            "the focal point and placeholder are set");

        // Not "forbidden": MediaAccess answers not_found for another account's asset, because
        // confirming that an id exists is itself a small leak. The new commands inherit that by
        // going through the same helper, which is the point of the shared base.
        Check.Fails(await framing.Handle(
                new SetMediaFramingCommand(Guid.NewGuid(), asset.Value, 0.5m, 0.5m, null), default),
            "media.not_found", "another account cannot reframe someone else's image, or learn it exists");

        var rendition = new SetMediaRenditionHandler(w.Media, w.Uow);

        Check.Fails(await rendition.Handle(new SetMediaRenditionCommand(
                owner, asset.Value, 1024, "png", null, null), default),
            "media.content_type", "a content type that is not a media type is refused");

        Check.Fails(await rendition.Handle(new SetMediaRenditionCommand(
                owner, asset.Value, 1024, "image/png", null, new[]
                {
                    new MediaVariantDto("Avif", 800, "covers/r-800.avif", 40_000),
                    new MediaVariantDto("Avif", 800, "covers/r-800b.avif", 41_000)
                }), default),
            "media.variant_duplicate", "one format at one width, once");

        Check.Fails(await rendition.Handle(new SetMediaRenditionCommand(
                owner, asset.Value, 1024, "image/png", null, new[]
                {
                    new MediaVariantDto("Heic", 800, "covers/r-800.heic", 40_000)
                }), default),
            "variant.format", "a format the pipeline does not produce is refused");

        Check.Ok(await rendition.Handle(new SetMediaRenditionCommand(
                owner, asset.Value, 1024, "image/png", null, new[]
                {
                    new MediaVariantDto("Avif", 800, "covers/r-800.avif", 40_000),
                    new MediaVariantDto("WebP", 800, "covers/r-800.webp", 52_000)
                }), default),
            "transfer details and variants recorded");

        var read = new GetMediaAssetHandler(w.Media, w.Guard);
        var dto = await read.Handle(new GetMediaAssetQuery(owner, asset.Value), default);
        Check.True(dto.Value.FocalX == 0.5m && dto.Value.Placeholder == "LEHV6n"
                   && dto.Value.ContentType == "image/png" && dto.Value.Variants.Count == 2,
            "every one of the new fields reaches the wire");

        // The filing was written and never read back, so an editor saving one field blanked the
        // other four. Now the single read carries all five, and the count a delete is refused with.
        Check.Ok(await new SetMediaLibraryDetailsHandler(w.Media, w.Uow).Handle(new SetMediaLibraryDetailsCommand(
                owner, asset.Value, "Rooftop, night", "IMG_2041.png", null, "CC BY 4.0", "Photo: N. N."), default),
            "the library details are written");
        w.Guard.Usages[(ReferencedResource.Media, asset.Value)] = 3;
        var filed = await read.Handle(new GetMediaAssetQuery(owner, asset.Value), default);
        Check.True(filed.Value.Title == "Rooftop, night" && filed.Value.OriginalFileName == "IMG_2041.png"
                   && filed.Value.License == "CC BY 4.0" && filed.Value.Attribution == "Photo: N. N."
                   && filed.Value.Usages == 3,
            $"and read back with the usage count ({filed.Value.Title}, {filed.Value.Usages})");

        // The read took no actor at all until this was written, and the storage key it returns is
        // the path the file is served from.
        Check.Fails(await read.Handle(new GetMediaAssetQuery(Guid.NewGuid(), asset.Value), default),
            "media.not_found", "and a second signed-in account is told the asset does not exist");
    }

    private static async Task LateConsent(TestWorld w, Guid owner, Guid portfolioId)
    {
        // A testimonial submitted without consent, which is the state the late route exists for.
        var submit = new SubmitFeedbackHandler(w.Portfolios, w.Feedback, w.Uow, w.Clock);
        var submitted = await submit.Handle(new SubmitFeedbackCommand(portfolioId, null, "Testimonial",
            "Nino", "nino@example.com", "Client", 5, "Delivered on time, every time."), default);
        Check.Ok(submitted, "a testimonial arrives without consent");

        var feedbackId = submitted.Value;
        var consent = new RecordFeedbackConsentHandler(w.Feedback, w.Portfolios, w.Uow, w.Clock);

        var gate = new ModerateFeedbackHandler(w.Feedback, w.Portfolios, w.Uow, w.Clock);
        Check.Fails(await gate.Handle(
                new ModerateFeedbackCommand(owner, feedbackId, Approve: true, null), default),
            "feedback.consent_required", "and cannot be published while that is true");

        Check.Ok(await consent.Handle(new RecordFeedbackConsentCommand(owner, feedbackId), default),
            "consent that arrived by reply can be recorded afterwards");

        // The date cannot be moved once set. An owner who could re-date it could make an old
        // consent look recent, which is the one thing the field exists to prevent.
        Check.Fails(await consent.Handle(new RecordFeedbackConsentCommand(owner, feedbackId), default),
            "feedback.consent_recorded", "consent is recorded once and cannot be re-dated");

        var moderate = new ModerateFeedbackHandler(w.Feedback, w.Portfolios, w.Uow, w.Clock);
        Check.Ok(await moderate.Handle(
                new ModerateFeedbackCommand(owner, feedbackId, Approve: true, null), default),
            "and the testimonial it unblocked can now be published");
    }
}
