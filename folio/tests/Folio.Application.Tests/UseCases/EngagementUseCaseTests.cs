using Folio.Application.Feedbacks;
using Folio.Application.Portfolios;
using Folio.Application.Sharing;
using Folio.Application.Work;
using Folio.Domain.Common;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>Feedback moderation, sharing, and the deletion cascade that ends the run.</summary>
public static class EngagementUseCaseTests
{
    public static async Task Run(TestWorld w, Guid owner, Guid portfolioId, Guid projectId, Guid designId)
    {
        Check.Section("Feedback policy and moderation");

        var policy = new UpdateFeedbackPolicyHandler(w.Portfolios, w.Uow);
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

        var list = new ListFeedbackHandler(w.Feedback, w.Portfolios);
        var queue = await list.Handle(new ListFeedbackQuery(owner, portfolioId, "Pending", null, null), default);
        Check.True(queue.Value.TotalCount == 2,
            "the moderation queue shows both pending items, consented or not");
        Check.Fails(await list.Handle(new ListFeedbackQuery(Guid.NewGuid(), portfolioId, null, null, null), default),
            "portfolio.forbidden", "a stranger cannot read the moderation queue");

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

        var single = new GetFeedbackHandler(w.Feedback, w.Portfolios);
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

        var create = new CreateShareLinkHandler(w.Portfolios, w.Links, w.Uow, w.Clock);
        Check.Fails(await create.Handle(new CreateShareLinkCommand(owner, portfolioId, "Bad lens",
                w.Clock.UtcNow.AddDays(3), Array.Empty<Guid>(), null, "Astronaut"), default),
            "sharelink.lens", "unknown audience lens rejected");

        var link = await create.Handle(new CreateShareLinkCommand(owner, portfolioId, "Bank of Georgia — .NET role",
            w.Clock.UtcNow.AddDays(14), new[] { projectId }, "These two match your posting.", "Recruiter"), default);
        Check.Ok(link, "targeted share link created");
        Check.True(link.Value.Url == $"/s/{link.Value.Token}", "the caller gets a ready-to-send path");

        var open = new OpenShareLinkHandler(w.Links, w.Portfolios, w.Uow, w.Clock);
        var opened = await open.Handle(new OpenShareLinkCommand(link.Value.Token), default);
        Check.True(opened.Value.Lens == "Recruiter" && opened.Value.ViewCount == 1,
            "opening records the view and returns the lens");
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

        Check.Ok(await new DeleteShareLinkHandler(w.Links, w.Portfolios, w.Uow)
            .Handle(new DeleteShareLinkCommand(owner, link.Value.ShareLinkId), default), "share link deleted");

        Check.Section("Work lifecycle and deletion");

        var archive = new ArchiveWorkItemHandler(w.Work, w.Portfolios, w.Uow);
        Check.Ok(await archive.Handle(new ArchiveWorkItemCommand(owner, projectId), default), "work item archived");
        Check.Fails(await new UnpublishWorkItemHandler(w.Work, w.Portfolios, w.Uow)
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

        var deleteWork = new DeleteWorkItemHandler(w.Work, w.Portfolios, w.Uow);
        Check.Ok(await deleteWork.Handle(new DeleteWorkItemCommand(owner, designId), default),
            "design work deleted");
        var portfolio = await w.Portfolios.GetById(new PortfolioId(portfolioId), default);
        Check.True(portfolio is not null && !portfolio.Showcase.Contains(new WorkItemId(designId)),
            "deleting a work item removes it from the showcase");

        var deletePortfolio = new DeletePortfolioHandler(
            w.Portfolios, w.Work, w.Feedback, w.Links, w.Themes, w.Uow);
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
