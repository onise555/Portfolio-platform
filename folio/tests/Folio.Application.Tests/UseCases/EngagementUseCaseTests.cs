using Folio.Application.Feedbacks;
using Folio.Application.Portfolios;
using Folio.Application.Sharing;
using Folio.Application.Work;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;
using Folio.Domain.Work;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>Feedback moderation, sharing, and the deletion cascade that ends the run.</summary>
public static class EngagementUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId, Guid projectId, Guid designId)
    {
        Check.Section("Feedback policy and moderation");

        var policy = new UpdateFeedbackPolicyHandler(w.Portfolios, w.Uow, w.Versions, w.Preconditions, w.Clock);
        Check.Ok(await policy.Handle(new UpdateFeedbackPolicyCommand(
                owner, portfolioId, false, true, true, false), default), "feedback closed by policy");

        var submit = new SubmitFeedbackHandler(w.Portfolios, w.Feedback, w.Uow, w.Clock);
        Check.Fails(await submit.Handle(new SubmitFeedbackCommand(portfolioId, null, "Testimonial",
                "Anon", null, null, null, "This should not be accepted."), default),
            "feedback.closed", "a closed policy refuses submissions");

        Check.Ok(await policy.Handle(new UpdateFeedbackPolicyCommand(
                owner, portfolioId, true, true, false, true), default),
            "policy reopened, now requiring identity and a rating");

        Check.Fails(await submit.Handle(new SubmitFeedbackCommand(portfolioId, null, "Testimonial",
                "Anon", null, null, 5, "Anonymous but rated."), default),
            "feedback.auth_required", "anonymous submission refused when identity is required");
        Check.Fails(await submit.Handle(new SubmitFeedbackCommand(portfolioId, null, "Testimonial",
                "Chris", "chris@example.com", "Client", null, "No rating supplied here."), default),
            "feedback.rating_required", "missing rating refused when the policy demands one");
        Check.Fails(await submit.Handle(new SubmitFeedbackCommand(portfolioId, null, "Rumour",
                "Chris", "chris@example.com", null, 5, "Unknown kind of feedback."), default),
            "feedback.kind", "unknown feedback kind rejected");

        // A testimonial published without consent would put someone's name on a page they never
        // agreed to appear on, so consent travels with the submission - it is the author's to give
        // on the form, not the owner's to assume at approval.
        var withoutConsent = await submit.Handle(new SubmitFeedbackCommand(portfolioId, projectId, "Testimonial",
            "Nino", "nino@example.com", "Client", 5,
            "Delivered on time, every time."), default);
        Check.Ok(withoutConsent, "a testimonial can be submitted without consenting to publication");

        var pending = await submit.Handle(new SubmitFeedbackCommand(portfolioId, projectId, "Testimonial",
            "Chris", "chris@example.com", "Client — CEO series", 5,
            "Fast, reliable delivery across every episode.", ConsentsToPublication: true), default);
        Check.Ok(pending, "valid feedback accepted");

        var gate = new ModerateFeedbackHandler(w.Feedback, w.Portfolios, w.Uow, w.Clock);
        Check.Fails(await gate.Handle(
                new ModerateFeedbackCommand(owner, withoutConsent.Value, Approve: true, null), default),
            "feedback.consent_required",
            "a testimonial whose author never consented cannot be published, however the owner feels");

        var placed = await submit.Handle(new SubmitFeedbackCommand(portfolioId, projectId, "Question",
            "Lika", "lika@example.com", null, 5, "Where was the lighthouse scene shot?",
            Country: "de", Referer: "https://www.linkedin.com/feed/", OwnHost: "folio.example"), default);
        Check.Ok(placed, "a question arrives with the headers the edge and the browser sent");
        var placedRow = w.Feedback.Items[new FeedbackId(placed.Value)];
        Check.True(placedRow.Origin.Country == "DE" && placedRow.Origin.ReferrerHost == "www.linkedin.com",
            "and keeps where it came from, as a country and a host");
        w.Feedback.Items.Remove(placedRow.Id);

        var list = new ListFeedbackHandler(w.Feedback, w.Portfolios, w.Work);
        var queue = await list.Handle(new ListFeedbackQuery(owner, portfolioId, "Pending", null, null), default);
        Check.True(queue.Value.TotalCount == 2,
            "the moderation queue shows both pending items, consented or not");

        Check.Section("Feedback / screened by the model, as the owner");

        var moderator = new ScriptedModerator();
        var screen = new ScreenFeedbackHandler(w.Feedback, w.Portfolios, moderator, w.Uow, w.Clock);

        var spam = await submit.Handle(new SubmitFeedbackCommand(portfolioId, null, "Question",
            "Bot", "bot@example.com", null, 5, "Buy followers now, best prices."), default);
        Check.Fails(await screen.Handle(new ScreenFeedbackCommand(Guid.NewGuid(), spam.Value), default),
            "portfolio.forbidden", "a stranger cannot have the model screen somebody's queue");

        var rejected = await screen.Handle(new ScreenFeedbackCommand(owner, spam.Value), default);
        Check.Ok(rejected, "the owner can");
        Check.True(rejected.Value.Status == "Rejected" && rejected.Value.Screening == "Rejected"
                   && rejected.Value.RejectionReason == "Advertising, not feedback." && rejected.Value.ScreenedAt is not null,
            "spam is rejected with the model's sentence as the reason");
        Check.Fails(await screen.Handle(new ScreenFeedbackCommand(owner, spam.Value), default),
            "feedback.not_pending", "and is not screened twice");

        var escalated = await screen.Handle(new ScreenFeedbackCommand(owner, withoutConsent.Value), default);
        Check.Ok(escalated, "a testimonial the model would publish");
        Check.True(escalated.Value.Status == "Pending" && escalated.Value.Screening == "Escalated"
                   && escalated.Value.ScreeningNote!.Contains("consents", StringComparison.Ordinal),
            "is escalated instead when its author has not consented, with the reason in the note");
        Check.Fails(await screen.Handle(new ScreenFeedbackCommand(owner, withoutConsent.Value), default),
            "feedback.screened", "and an escalated item is not screened again");

        var legal = await submit.Handle(new SubmitFeedbackCommand(portfolioId, null, "Question",
            "Sam", "sam@example.com", null, 5, "My lawyer will be in touch about the footage."), default);
        var unsure = await screen.Handle(new ScreenFeedbackCommand(owner, legal.Value), default);
        Check.True(unsure.IsSuccess && unsure.Value.Status == "Pending" && unsure.Value.Screening == "Escalated",
            "what the model is unsure of waits for a person");

        var fine = await submit.Handle(new SubmitFeedbackCommand(portfolioId, null, "Question",
            "Lee", "lee@example.com", null, 5, "Which renderer did the short use?"), default);
        moderator.Answers = false;
        Check.Fails(await screen.Handle(new ScreenFeedbackCommand(owner, fine.Value), default),
            "moderation.unavailable", "a model that cannot answer leaves the item pending");
        moderator.Answers = true;
        moderator.Available = false;
        Check.Fails(await screen.Handle(new ScreenFeedbackCommand(owner, fine.Value), default),
            "moderation.unavailable", "and so does a deployment with no model at all");
        moderator.Available = true;
        var published = await screen.Handle(new ScreenFeedbackCommand(owner, fine.Value), default);
        Check.True(published.IsSuccess && published.Value.Status == "Published" && published.Value.Screening == "Published",
            "a plain question is published outright");
        Check.Fails(await list.Handle(new ListFeedbackQuery(Guid.NewGuid(), portfolioId, null, null, null), default),
            "portfolio.forbidden", "a stranger cannot read the moderation queue");

        Check.Section("Feedback / what the author can ask for");

        // ARCHITECTURE's security registry named this and marked it missing. A testimonial holds
        // somebody else's name, email and description of themselves, indefinitely, and Withdraw
        // deliberately keeps all three - correctly, since withdrawal is not erasure.

        var export = new ExportFeedbackAuthorHandler(w.Feedback, w.Portfolios);

        var held = await export.Handle(
            new ExportFeedbackAuthorQuery(owner, portfolioId, "chris@example.com"), default);
        Check.Ok(held, "an owner can produce everything held about one author");
        Check.True(held.Value.Count == 1, $"which is the one record they left (got {held.Value.Count})");
        Check.True(held.Value.Entries[0].DisplayName == "Chris"
                   && held.Value.Entries[0].Context == "Client — CEO series",
            "including the fields that identify them, which is the point of a subject access request");

        // Holding nothing is an answer the owner has to be able to give. A 404 would say the
        // request failed when what actually happened is that it was answered.
        var nothing = await export.Handle(
            new ExportFeedbackAuthorQuery(owner, portfolioId, "stranger@example.com"), default);
        Check.Ok(nothing, "holding nothing about someone is a successful answer, not a 404");
        Check.True(nothing.Value.Count == 0, "and reports zero records");

        Check.Fails(await export.Handle(
                new ExportFeedbackAuthorQuery(Guid.NewGuid(), portfolioId, "chris@example.com"), default),
            "portfolio.forbidden",
            "a stranger cannot read an author's data out of somebody else's portfolio");
        Check.Fails(await export.Handle(
                new ExportFeedbackAuthorQuery(owner, portfolioId, "not-an-address"), default),
            "email.invalid", "and the address has to be one");

        var erase = new EraseFeedbackAuthorHandler(w.Feedback, w.Portfolios, w.Uow);

        Check.Fails(await erase.Handle(
                new EraseFeedbackAuthorCommand(Guid.NewGuid(), portfolioId, "nino@example.com"), default),
            "portfolio.forbidden", "and a stranger cannot erase from it either");

        var erased = await erase.Handle(
            new EraseFeedbackAuthorCommand(owner, portfolioId, "nino@example.com"), default);
        Check.Ok(erased, "an owner can honour an erasure request");
        Check.True(erased.Value == 1, $"and is told how many records went (got {erased.Value})");

        var afterwards = await export.Handle(
            new ExportFeedbackAuthorQuery(owner, portfolioId, "nino@example.com"), default);
        Check.True(afterwards.Value.Count == 0,
            "after which nothing is held about them - erasure means gone, not hidden");

        // Chris is untouched. An erasure that reached further than the person who asked would be
        // its own kind of failure, and this is the assertion that would catch a predicate matching
        // more rows than it should.
        Check.True((await export.Handle(
            new ExportFeedbackAuthorQuery(owner, portfolioId, "chris@example.com"), default)).Value.Count == 1,
            "and nobody else's record was touched");

        Check.Ok(await erase.Handle(
                new EraseFeedbackAuthorCommand(owner, portfolioId, "nino@example.com"), default),
            "erasing again succeeds with nothing to erase, so a repeated request is not an error");

        var publicList = new ListPublishedFeedbackHandler(w.Feedback, w.Portfolios);
        var visible = await publicList.Handle(new ListPublishedFeedbackQuery("onise-dev", null, null), default);
        Check.True(visible.Value.Items.All(f => f.Id != pending.Value),
            "pending feedback is invisible to visitors");

        var reply = new ReplyToFeedbackHandler(w.Feedback, w.Portfolios, w.Uow, w.Clock);
        Check.Fails(await reply.Handle(new ReplyToFeedbackCommand(owner, pending.Value, "Thanks!"), default),
            "feedback.not_published", "replying before approval rejected");

        var moderate = new ModerateFeedbackHandler(w.Feedback, w.Portfolios, w.Uow, w.Clock);
        Check.Fails(await moderate.Handle(new ModerateFeedbackCommand(owner, pending.Value, false, "  "), default),
            "feedback.reason_required", "rejection without a reason refused");
        Check.Ok(await moderate.Handle(new ModerateFeedbackCommand(owner, pending.Value, true, null), default),
            "feedback approved");
        Check.Ok(await reply.Handle(new ReplyToFeedbackCommand(owner, pending.Value, "Thank you, Chris!"), default),
            "owner replied to published feedback");

        visible = await publicList.Handle(new ListPublishedFeedbackQuery("onise-dev", null, null), default);
        Check.True(visible.Value.Items.Any(f => f.Reply is not null && f.AuthorContext == "Client — CEO series"),
            "the published projection carries the reply and author context");

        var single = new GetFeedbackHandler(w.Feedback, w.Portfolios, w.Work);
        Check.Fails(await single.Handle(new GetFeedbackQuery(Guid.NewGuid(), pending.Value), default),
            "portfolio.forbidden", "a stranger cannot read one entry either");
        var one = await single.Handle(new GetFeedbackQuery(owner, pending.Value), default);
        Check.True(one.Value.Content.Reply is not null, "the item resource returns the moderated entry");

        var withdraw = new WithdrawFeedbackHandler(w.Feedback, w.Portfolios, w.Uow);
        Check.Ok(await withdraw.Handle(new WithdrawFeedbackCommand(owner, pending.Value, "Client asked"), default),
            "a published testimonial can be withdrawn");
        visible = await publicList.Handle(new ListPublishedFeedbackQuery("onise-dev", null, null), default);
        Check.True(visible.Value.Items.All(f => f.Id != pending.Value),
            "and it disappears from the public list without being deleted");
        Check.Fails(await withdraw.Handle(new WithdrawFeedbackCommand(owner, pending.Value, "again"), default),
            "feedback.not_published", "withdrawing twice is refused");

        var note = await submit.Handle(new SubmitFeedbackCommand(portfolioId, null, "PrivateNote",
            "Recruiter", "r@example.com", null, 4, "Reaching out about a backend role."), default);
        Check.Ok(note, "private note accepted");
        visible = await publicList.Handle(new ListPublishedFeedbackQuery("onise-dev", null, null), default);
        Check.True(visible.Value.Items.All(f => f.Id != note.Value), "private notes never surface publicly");

        Check.Ok(await new DeleteFeedbackHandler(w.Feedback, w.Portfolios, w.Uow)
            .Handle(new DeleteFeedbackCommand(owner, note.Value), default), "feedback deleted");

        Check.Section("Share links");
        var stranger = Guid.NewGuid();

        var create = new CreateShareLinkHandler(w.Portfolios, w.Links, w.Disciplines, w.Work, w.Uow, w.Clock);
        Check.Fails(await create.Handle(new CreateShareLinkCommand(owner, portfolioId, "Bad lens",
                w.Clock.UtcNow.AddDays(3), Array.Empty<Guid>(), null, "Astronaut"), default),
            "sharelink.lens", "unknown audience lens rejected");

        var link = await create.Handle(new CreateShareLinkCommand(owner, portfolioId, "Bank of Georgia — .NET role",
            w.Clock.UtcNow.AddDays(14), new[] { projectId }, "These two match your posting.", "Recruiter"), default);
        Check.Ok(link, "targeted share link created");
        Check.True(link.Value.Url == $"/s/{link.Value.Token}", "the caller gets a ready-to-send path");

        var open = new OpenShareLinkHandler(w.Links, w.Portfolios, w.Uow, w.Clock);
        var opened = await open.Handle(new OpenShareLinkCommand(link.Value.Token,
            Country: "de", Referrer: "https://www.linkedin.com/feed/?trk=abc"), default);
        Check.True(opened.Value.Lens == "Recruiter" && opened.Value.ViewCount == 1,
            "opening records the view and returns the lens");
        Check.True(typeof(Folio.Application.Contracts.ShareLinkOpenedDto).GetProperty("Label") is null,
            "and never the link's label - the owner was promised the reader never sees it");

        // The view log: one row per opening, with where it came from reduced to what SPEC §4.4
        // allows - a country code and a host, never a path and never an address.
        var views = new ListShareLinkViewsHandler(w.Links, w.Portfolios, w.Work);
        var logged = await views.Handle(new ListShareLinkViewsQuery(owner, link.Value.ShareLinkId), default);
        Check.True(logged.IsSuccess && logged.Value.Count == 1, "an opening is one row in the view log");
        Check.True(logged.Value[0] is { Country: "DE", ReferrerHost: "www.linkedin.com", WorkSlug: null, Lens: "Recruiter" },
            "the row keeps the country as a code, the referrer as a host, and names no piece");
        Check.Fails(await views.Handle(new ListShareLinkViewsQuery(stranger, link.Value.ShareLinkId), default),
            "portfolio.forbidden", "a stranger cannot read another owner's view log");

        var piece = new RecordShareLinkPieceViewHandler(w.Links, w.Uow, w.Clock);
        Check.Ok(await piece.Handle(new RecordShareLinkPieceViewCommand(link.Value.Token, "ledger", "XX", "not a url"), default),
            "a piece read through the link is logged");
        logged = await views.Handle(new ListShareLinkViewsQuery(owner, link.Value.ShareLinkId), default);
        Check.True(logged.Value.Count == 2 && logged.Value.Any(v => v is { WorkSlug: "ledger", Country: "XX", ReferrerHost: null }),
            "the piece row names the slug, keeps the edge's unknown-country code and drops a referrer that is not a URL");
        var reread = await new GetShareLinkHandler(w.Links, w.Portfolios, w.Clock)
            .Handle(new GetShareLinkQuery(owner, link.Value.ShareLinkId), default);
        Check.True(reread.Value.ViewCount == 1, "reading a piece does not count as another opening of the link");
        Check.Fails(await open.Handle(new OpenShareLinkCommand("not-a-real-token-value-at-all-here"), default),
            "sharelink.not_found", "an unknown token answers not_found");

        var update = new UpdateShareLinkHandler(w.Links, w.Portfolios, w.Uow, w.Clock);
        Check.Ok(await update.Handle(new UpdateShareLinkCommand(owner, link.Value.ShareLinkId,
                "Bank of Georgia - Senior .NET", w.Clock.UtcNow.AddDays(30),
                new[] { projectId }, "Updated intro.", "Engineer"), default),
            "a share link can be re-aimed without minting a new token");

        var reopened = await open.Handle(new OpenShareLinkCommand(link.Value.Token), default);
        Check.True(reopened.Value.Lens == "Engineer", "the same URL now carries the new lens");

        var revoke = new RevokeShareLinkHandler(w.Links, w.Portfolios, w.Uow, w.Clock);
        Check.Ok(await revoke.Handle(new RevokeShareLinkCommand(owner, link.Value.ShareLinkId), default),
            "the link is revoked");
        Check.Fails(await update.Handle(new UpdateShareLinkCommand(owner, link.Value.ShareLinkId,
                "Trying to resurrect", w.Clock.UtcNow.AddDays(30), Array.Empty<Guid>(), null, "None"), default),
            "sharelink.revoked", "and editing cannot quietly bring it back");

        Check.Section("Preview links");

        // A draft, which is the entire point: before this existed, showing an unfinished case
        // study to anyone meant publishing it first.
        var draft = WorkItem.Create(
            new PortfolioId(portfolioId), "Unfinished film", "Still in the edit.",
            Slug.Create("unfinished-film").Value,
            DateRange.Create(DateOnly.FromDateTime(w.Clock.UtcNow.AddMonths(-2).DateTime), null).Value,
            new[] { DisciplineId.New() }).Value;

        w.Work.Items[draft.Id] = draft;
        Check.True(draft.State == PublicationState.Draft, "the fixture really is a draft");

        var plain = await create.Handle(new CreateShareLinkCommand(owner, portfolioId, "Published only",
            w.Clock.UtcNow.AddDays(14), Array.Empty<Guid>(), null, "Recruiter"), default);

        var preview = await create.Handle(new CreateShareLinkCommand(owner, portfolioId, "Review copy",
            w.Clock.UtcNow.AddDays(14), Array.Empty<Guid>(), null, "Recruiter",
            IncludesDrafts: true), default);

        var previewItem = new PreviewWorkItemHandler(w.Links, w.Portfolios, w.Work, w.Media, w.Clock);
        var previewList = new PreviewPortfolioHandler(w.Links, w.Portfolios, w.Work, w.Media, w.Technologies, w.Clock);

        // The two halves of the flag, asserted against each other. Either one alone would pass
        // while the flag was still being ignored.
        Check.Fails(await previewItem.Handle(
                new PreviewWorkItemQuery(plain.Value.Token, "unfinished-film"), default),
            "work.not_found", "an ordinary link cannot reach a draft");

        var seen = await previewItem.Handle(
            new PreviewWorkItemQuery(preview.Value.Token, "unfinished-film"), default);
        Check.True(seen.IsSuccess, "a preview link can");
        Check.True(seen.Value.Title == "Unfinished film", "and returns the draft's own content");

        var listed = await previewList.Handle(new PreviewPortfolioQuery(preview.Value.Token), default);
        Check.True(listed.IsSuccess && listed.Value.Any(i => i.Slug == "unfinished-film"),
            "the preview listing includes the draft");

        var plainList = await previewList.Handle(new PreviewPortfolioQuery(plain.Value.Token), default);
        Check.True(plainList.IsSuccess && !plainList.Value.Any(i => i.Slug == "unfinished-film"),
            "and the ordinary listing does not");

        // ARCHITECTURE 02.5b, and BUILD-PLAN's ShareLink.Focus. The field was written by
        // ShareLink.Create, stored, indexed and guarded by ReferenceGuard against its discipline
        // being deleted - and no command, request or endpoint ever passed it, while no query ever
        // read it. A link created "leaning toward film" came back in the same order as one leaning
        // nowhere.
        //
        // The section states two rules that pull against each other, and both are asserted here.
        // A focused link leans hard, because it is private and shaping it is legitimate. And no
        // rendered view may drop a discipline to zero, because hiding one by omission is a lie.

        var film = Discipline.Create("Film", Slug.Create("film").Value, 0).Value;
        var games = Discipline.Create("Games", Slug.Create("games").Value, 1).Value;
        w.Disciplines.Items[film.Id] = film;
        w.Disciplines.Items[games.Id] = games;

        var filmPiece = WorkItem.Create(
            new PortfolioId(portfolioId), "A short", "Two minutes.",
            Slug.Create("a-short").Value,
            DateRange.Create(new DateOnly(2026, 2, 1), null).Value, new[] { film.Id }).Value;

        var gamePiece = WorkItem.Create(
            new PortfolioId(portfolioId), "A prototype", "One mechanic.",
            Slug.Create("a-prototype").Value,
            DateRange.Create(new DateOnly(2026, 3, 1), null).Value, new[] { games.Id }).Value;

        w.Work.Items[filmPiece.Id] = filmPiece;
        w.Work.Items[gamePiece.Id] = gamePiece;

        var leaning = await create.Handle(new CreateShareLinkCommand(owner, portfolioId,
            "For a film studio", w.Clock.UtcNow.AddDays(14), Array.Empty<Guid>(), null, "Client",
            IncludesDrafts: true, Focus: film.Id.Value), default);
        Check.Ok(leaning, "a link can be created leaning toward a discipline");

        var leaningList = await previewList.Handle(new PreviewPortfolioQuery(leaning.Value.Token), default);
        Check.True(leaningList.IsSuccess, "and it lists the portfolio");

        var order = leaningList.Value.Select(i => i.Slug).ToList();

        Check.True(order.IndexOf("a-short") >= 0 && order.IndexOf("a-prototype") >= 0,
            "with both disciplines present - neither is hidden by omission");
        Check.True(order.IndexOf("a-short") < order.IndexOf("a-prototype"),
            $"the focused discipline leads (order: {string.Join(", ", order)})");

        // The half that is easy to lose: without the focus, the leaning must not persist.
        var neutral = await create.Handle(new CreateShareLinkCommand(owner, portfolioId,
            "For anyone", w.Clock.UtcNow.AddDays(14), Array.Empty<Guid>(), null, "Client",
            IncludesDrafts: true), default);

        var neutralList = await previewList.Handle(new PreviewPortfolioQuery(neutral.Value.Token), default);
        Check.True(neutralList.Value.Count == leaningList.Value.Count,
            "an unfocused link shows exactly as much - focus reorders, it never removes");

        // A focus naming nothing would sort by nothing and look like the feature working.
        Check.Fails(await create.Handle(new CreateShareLinkCommand(owner, portfolioId,
                "Leaning nowhere real", w.Clock.UtcNow.AddDays(14), Array.Empty<Guid>(), null,
                "Client", Focus: Guid.NewGuid()), default),
            "discipline.not_found", "and a focus on a discipline that does not exist is refused");

        // Scoping: a link aimed at one item must not become a key to the rest.
        var scoped = await create.Handle(new CreateShareLinkCommand(owner, portfolioId, "One item only",
            w.Clock.UtcNow.AddDays(14), Array.Empty<Guid>(), null, "Recruiter",
            IncludesDrafts: true, ScopedTo: draft.Id.Value), default);

        Check.True((await previewItem.Handle(
                new PreviewWorkItemQuery(scoped.Value.Token, "unfinished-film"), default)).IsSuccess,
            "a scoped link reaches the item it names");
        Check.Fails(await previewItem.Handle(
                new PreviewWorkItemQuery(scoped.Value.Token, "subtitle-translator-v2"), default),
            "work.not_found", "and nothing else - not even something already published");

        // Expiry and revocation have to close the preview too, or the link outlives its own terms.
        var revokePreview = new RevokeShareLinkHandler(w.Links, w.Portfolios, w.Uow, w.Clock);
        await revokePreview.Handle(new RevokeShareLinkCommand(owner, preview.Value.ShareLinkId), default);
        Check.Fails(await previewItem.Handle(
                new PreviewWorkItemQuery(preview.Value.Token, "unfinished-film"), default),
            "sharelink.not_found", "a revoked preview link stops reaching the draft");

        var expiring = await create.Handle(new CreateShareLinkCommand(owner, portfolioId, "Short lived",
            w.Clock.UtcNow.AddDays(1), Array.Empty<Guid>(), null, "Recruiter",
            IncludesDrafts: true), default);

        w.Clock.Advance(TimeSpan.FromDays(2));
        Check.Fails(await previewItem.Handle(
                new PreviewWorkItemQuery(expiring.Value.Token, "unfinished-film"), default),
            "sharelink.not_found", "and so does an expired one");
        w.Clock.Advance(TimeSpan.FromDays(-2));

        Check.Ok(await new DeleteShareLinkHandler(w.Links, w.Portfolios, w.Uow)
            .Handle(new DeleteShareLinkCommand(owner, link.Value.ShareLinkId), default), "share link deleted");

        Check.Section("Work lifecycle and deletion");

        var archive = new ArchiveWorkItemHandler(w.Work, w.Portfolios, w.Uow, w.Clock);
        Check.Ok(await archive.Handle(new ArchiveWorkItemCommand(owner, projectId), default), "work item archived");
        Check.Fails(await new UnpublishWorkItemHandler(w.Work, w.Portfolios, w.Uow, w.Clock)
                .Handle(new UnpublishWorkItemCommand(owner, projectId), default),
            "work.not_published", "an archived item cannot be unpublished");

        var slug = new ChangeWorkItemSlugHandler(w.Work, w.Portfolios, w.Uow, w.Clock);
        Check.Ok(await slug.Handle(new ChangeWorkItemSlugCommand(owner, projectId, "subtitle-translator-v2"), default),
            "work slug changed");
        Check.Fails(await slug.Handle(new ChangeWorkItemSlugCommand(owner, projectId, "ceo-ep4"), default),
            "work.slug_taken", "a slug already used in the portfolio is refused");

        Check.Ok(await new UpdateWorkItemSeoHandler(w.Work, w.Portfolios, w.Uow)
            .Handle(new UpdateWorkItemSeoCommand(owner, projectId, "Subtitle Translator", "Georgian subtitles, live."),
                default), "seo metadata updated");
        Check.Fails(await new UpdateWorkItemSeoHandler(w.Work, w.Portfolios, w.Uow)
            .Handle(new UpdateWorkItemSeoCommand(owner, projectId, new string('x', 80), null), default),
            "seo.title_long", "an over-long meta title is refused");

        Check.Ok(await new ReplaceWorkItemTagsHandler(w.Work, w.Portfolios, w.Uow)
            .Handle(new ReplaceWorkItemTagsCommand(owner, projectId, new[] { Guid.NewGuid() }), default),
            "tags replaced");

        var deleteWork = new DeleteWorkItemHandler(w.Work, w.Portfolios, w.Binned, w.Uow, w.Clock);

        // Twice, because deleting is now two acts: the first bins it and the second destroys it.
        // Every delete in this system used to be irreversible, on a button beside the one that
        // edits, and a work item is months of writing with a revision history that is worthless
        // once the item is gone.
        Check.Ok(await deleteWork.Handle(new DeleteWorkItemCommand(owner, designId), default),
            "design work goes to the bin");

        Check.True(w.Work.Items[new WorkItemId(designId)].DeletedAt is not null,
            "and is marked as binned rather than removed");

        Check.Ok(await deleteWork.Handle(new DeleteWorkItemCommand(owner, designId), default),
            "and a second delete destroys it");
        var portfolio = await w.Portfolios.GetById(new PortfolioId(portfolioId), default);
        Check.True(portfolio is not null && !portfolio.Showcase.Contains(new WorkItemId(designId)),
            "deleting a work item removes it from the showcase");

        var deletePortfolio = new DeletePortfolioHandler(w.Portfolios, w.Cascade, w.Uow);
        Check.Fails(await deletePortfolio.Handle(new DeletePortfolioCommand(Guid.NewGuid(), portfolioId), default),
            "portfolio.forbidden", "a stranger cannot delete the portfolio");
        Check.Ok(await deletePortfolio.Handle(new DeletePortfolioCommand(owner, portfolioId), default),
            "owner deleted the portfolio");
        // Scoped to the deleted portfolio, not counted globally. A global zero was only ever
        // true because one portfolio existed, and it would have called a cascade that reached
        // into someone else's data a success - which is the one failure worth catching here.
        var pid = new Folio.Domain.Common.PortfolioId(portfolioId);

        Check.True(w.Work.Items.Values.All(x => x.PortfolioId != pid)
                   && w.Feedback.Items.Values.All(x => x.PortfolioId != pid)
                   && w.Links.Items.Values.All(x => x.PortfolioId != pid),
            "deletion cascaded to this portfolio's work items, feedback and share links");

        Check.True(w.Portfolios.Items.Count > 0
                   && w.Feedback.Items.Values.Any(x => x.PortfolioId != pid),
            "and stopped there: another portfolio's feedback is untouched");

    }
}
