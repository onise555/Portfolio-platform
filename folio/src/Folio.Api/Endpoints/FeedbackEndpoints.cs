using Folio.Api.Common;
using Folio.Api.Infrastructure;
using Folio.Api.Requests;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Application.Copilot;
using Folio.Application.Feedbacks;

namespace Folio.Api.Endpoints;

public static class FeedbackEndpoints
{
    public static IEndpointRouteBuilder MapFeedbackEndpoints(this IEndpointRouteBuilder app)
    {
        // Where it came from, to the visit module's rule: the country is CF-IPCountry as the
        // edge sets it, the referrer is a host, the page is the path when the referrer is this
        // site. No address is read and none is stored.
        app.MapPost("/api/v1/public/portfolios/{portfolioId:guid}/feedback", async (
                Guid portfolioId, SubmitFeedbackRequest r, HttpContext http,
                ICommandHandler<SubmitFeedbackCommand, Guid> h, CancellationToken ct) =>
            ApiResults.Created(await h.Handle(new SubmitFeedbackCommand(portfolioId, r.WorkItemId, r.Kind,
                r.AuthorName, r.AuthorEmail, r.AuthorContext, r.Rating, r.Body, r.ConsentsToPublication,
                http.Request.Headers["CF-IPCountry"].ToString(), http.Request.Headers.Referer.ToString(),
                http.Request.Host.Host, r.Face), ct),
                id => $"/api/v1/feedback/{id}"))
            .WithTags("Feedback (public)")
            .WithName("SubmitFeedback")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("The portfolio's FeedbackPolicy decides whether it lands pending or published.")
            .RequireRateLimiting(RateLimitPolicies.Feedback)
            .GuardedAgainstBots();

        app.MapGet("/api/v1/public/portfolios/{portfolioSlug}/feedback", async (string portfolioSlug,
                int? page, int? size, Guid? workItemId, HttpContext http,
                IQueryHandler<ListPublishedFeedbackQuery, Page<FeedbackPublicDto>> h,
                CancellationToken ct) =>
            CachedResults.Public(http,
                await h.Handle(new ListPublishedFeedbackQuery(portfolioSlug, page, size, workItemId), ct), 30))
            .WithTags("Feedback (public)")
            .CacheOutput(Folio.Api.Caching.NegativeCachePolicy.PolicyName)
            .WithName("ListPublishedFeedback")
            .Produces<Page<FeedbackPublicDto>>(StatusCodes.Status200OK)
            .WithSummary("Published testimonials only; author emails are never projected. ?workItemId= narrows "
                         + "to the feedback about one piece.");

        var group = app.MapGroup("/api/v1/portfolios/{portfolioId:guid}/feedback").WithTags("Feedback").WithFolioProblems();

        group.MapGet("/", (Guid portfolioId, string? status, int? page, int? size, string? kind, ICurrentUser user,
                IQueryHandler<ListFeedbackQuery, Page<FeedbackAdminDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListFeedbackQuery(actor, portfolioId, status, page, size, kind), ct)))
            .WithName("ListFeedback")
            .Produces<Page<FeedbackAdminDto>>(StatusCodes.Status200OK)
            .WithSummary("status=Pending is the moderation queue; kind=Testimonial|Question|PrivateNote narrows by kind.");

        group.MapPost("/import", async (Guid portfolioId, ImportTestimonialRequest r, ICurrentUser user,
            ICommandHandler<ImportTestimonialCommand, Guid> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            var result = await h.Handle(new ImportTestimonialCommand(actor, portfolioId, r.WorkItemId,
                r.AuthorName, r.AuthorContext, r.Rating, r.Body, r.OriginalDate), ct);
            return ApiResults.Created(result, id => $"/api/v1/feedback/{id}");
        })
            .WithName("ImportTestimonial")
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithSummary("For testimonials collected elsewhere (Upwork, email): published, flagged Imported.");

        // The two rights a person who left feedback here actually has, and the reason they are
        // owner-operated: feedback is left anonymously, so there is no account to authenticate
        // and a self-service portal would itself be a way to read strangers' addresses out of the
        // database. The request arrives as an email; these are how it gets honoured.

        // The people the two routes below are about, to pick from instead of typing an address.
        group.MapGet("/authors", (Guid portfolioId, ICurrentUser user,
                IQueryHandler<ListFeedbackAuthorsQuery, IReadOnlyList<FeedbackAuthorDto>> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ListFeedbackAuthorsQuery(actor, portfolioId), ct)))
            .WithName("ListFeedbackAuthors")
            .Produces<IReadOnlyList<FeedbackAuthorDto>>(StatusCodes.Status200OK)
            .WithSummary("Everyone who left an address: email, latest name, how many, when last. Newest first.");

        group.MapGet("/authors/{email}/export", (Guid portfolioId, string email, ICurrentUser user,
                IQueryHandler<ExportFeedbackAuthorQuery, FeedbackAuthorExportDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new ExportFeedbackAuthorQuery(actor, portfolioId, email), ct)))
            .WithName("ExportFeedbackAuthor")
            .Produces<FeedbackAuthorExportDto>(StatusCodes.Status200OK)
            .WithSummary("Everything held about one feedback author, for a subject access request. "
                         + "Holding nothing is a successful answer, not a 404.");

        group.MapDelete("/authors/{email}", async (Guid portfolioId, string email, ICurrentUser user,
            ICommandHandler<EraseFeedbackAuthorCommand, int> h, CancellationToken ct) =>
        {
            if (!user.TryActor(out var actor, out var deny)) return deny!;
            return ApiResults.Ok(await h.Handle(new EraseFeedbackAuthorCommand(actor, portfolioId, email), ct));
        })
            .WithName("EraseFeedbackAuthor")
            .Produces<int>(StatusCodes.Status200OK)
            .WithSummary("Erasure, not withdrawal: the records go. Returns how many, so the owner "
                         + "can say what was done. A testimonial body often names its own author.");

        var single = app.MapGroup("/api/v1/feedback/{feedbackId:guid}").WithTags("Feedback").WithFolioProblems();

        single.MapGet("/", (Guid feedbackId, ICurrentUser user,
                IQueryHandler<GetFeedbackQuery, FeedbackAdminDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new GetFeedbackQuery(actor, feedbackId), ct)))
            .WithName("GetFeedback")
            .Produces<FeedbackAdminDto>(StatusCodes.Status200OK);

        single.MapPost("/withdraw", (Guid feedbackId, WithdrawFeedbackRequest r, ICurrentUser user,
                ICommandHandler<WithdrawFeedbackCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(
                new WithdrawFeedbackCommand(actor, feedbackId, r.Reason), ct)))
            .WithName("WithdrawFeedback")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Takes a published testimonial off the site while keeping the record and the reason.");

        single.MapPost("/moderate", (Guid feedbackId, ModerateFeedbackRequest r, ICurrentUser user,
                ICommandHandler<ModerateFeedbackCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ModerateFeedbackCommand(actor, feedbackId, r.Approve, r.RejectionReason), ct)))
            .WithName("ModerateFeedback")
            .Produces(StatusCodes.Status204NoContent);

        single.MapGet("/reply-draft", (Guid feedbackId, ICurrentUser user,
                IQueryHandler<DraftFeedbackReplyQuery, ReplyDraftDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Ask(new DraftFeedbackReplyQuery(actor, feedbackId), ct)))
            .WithName("DraftFeedbackReply")
            .Produces<ReplyDraftDto>(StatusCodes.Status200OK)
            .WithSummary("A reply in the owner's voice to edit and post; by the model when there is one, "
                         + "by a template when not. Nothing is posted here.");

        single.MapPost("/screen", (Guid feedbackId, ICurrentUser user,
                ICommandHandler<ScreenFeedbackCommand, FeedbackAdminDto> h, CancellationToken ct) =>
            user.Guarded(actor => h.Send(new ScreenFeedbackCommand(actor, feedbackId), ct)))
            .WithName("ScreenFeedback")
            .Produces<FeedbackAdminDto>(StatusCodes.Status200OK)
            .WithSummary("Has the model read one pending item: published, rejected with its reason, "
                         + "or escalated with a note. Without a model the queue stays a person's.");

        single.MapPost("/consent", (Guid feedbackId, ICurrentUser user,
                ICommandHandler<RecordFeedbackConsentCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new RecordFeedbackConsentCommand(actor, feedbackId), ct)))
            .WithName("RecordFeedbackConsent")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("For consent that arrived by reply. Recorded once; the date cannot be moved.");

        single.MapPost("/reply", (Guid feedbackId, ReplyRequest r, ICurrentUser user,
                ICommandHandler<ReplyToFeedbackCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReplyToFeedbackCommand(actor, feedbackId, r.Text), ct)))
            .WithName("ReplyToFeedback")
            .Produces(StatusCodes.Status204NoContent);

        // The private side: a note or a question is dealt with, not published. Handled takes it
        // out of the open queue and leaves the record; reopen puts it back.
        single.MapPost("/handled", (Guid feedbackId, ICurrentUser user,
                ICommandHandler<MarkFeedbackHandledCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new MarkFeedbackHandledCommand(actor, feedbackId), ct)))
            .WithName("MarkFeedbackHandled")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Private notes and questions only; nothing becomes public. A testimonial is moderated instead.");

        single.MapPost("/reopen", (Guid feedbackId, ICurrentUser user,
                ICommandHandler<ReopenFeedbackCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new ReopenFeedbackCommand(actor, feedbackId), ct)))
            .WithName("ReopenFeedback")
            .Produces(StatusCodes.Status204NoContent);

        single.MapPost("/answer", (Guid feedbackId, AnswerFeedbackRequest r, ICurrentUser user,
                ICommandHandler<AnswerFeedbackCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new AnswerFeedbackCommand(actor, feedbackId, r.Body), ct)))
            .WithName("AnswerFeedback")
            .Produces(StatusCodes.Status204NoContent)
            .WithSummary("Emails the author through the outbox and records answeredAt. Needs email configured "
                         + "and an author address; an open private note is handled by being answered.");

        single.MapDelete("/", (Guid feedbackId, ICurrentUser user,
                ICommandHandler<DeleteFeedbackCommand, bool> h, CancellationToken ct) =>
            user.Guarded(actor => h.SendNoContent(new DeleteFeedbackCommand(actor, feedbackId), ct)))
            .WithName("DeleteFeedback")
            .Produces(StatusCodes.Status204NoContent);

        return app;
    }
}
