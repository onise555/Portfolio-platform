using Folio.Application.Abstractions;
using Folio.Application.Contracts;
using Folio.Application.Feedbacks;
using Folio.Application.Notifications;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;
using Folio.Domain.Notifications;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// The private side of the feedback queue and the channels it answers through: the people who
/// left an address, a note marked handled rather than published, an answer by email that waits
/// for a configured server, and a test message that says which channel is missing what.
/// </summary>
public static class MessagingUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();

        var owner = Some.User().WithEmail("messaging-owner@example.com").Build();
        var stranger = Some.User().WithEmail("messaging-stranger@example.com").Build();
        w.Users.Items[owner.Id] = owner;
        w.Users.Items[stranger.Id] = stranger;

        var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("messaging").Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;

        Feedback Add(FeedbackKind kind, string name, string? email, string body)
        {
            var author = Author.Create(name, email is null ? null : EmailAddress.Create(email).Value).Value;
            var made = Feedback.Submit(portfolio.Id, FeedbackPolicy.Default, FeedbackTarget.ForPortfolio(), kind,
                author, kind == FeedbackKind.Testimonial ? Rating.Create(5).Value : null,
                FeedbackBody.Create(body).Value, w.Clock, consentsToPublication: true).Value;
            w.Feedback.Items[made.Id] = made;
            w.Clock.Advance(TimeSpan.FromMinutes(1));
            return made;
        }

        var nino = Add(FeedbackKind.Testimonial, "Nino", "nino@example.com", "Worked with Onise for a year; a pleasure.");
        var note = Add(FeedbackKind.PrivateNote, "Recruiter", "Recruiter@Example.com", "Reaching out about a backend role.");
        var later = Add(FeedbackKind.PrivateNote, "R. Recruiter", "recruiter@example.com", "Following up on the role.");
        var question = Add(FeedbackKind.Question, "Dato", "dato@example.com", "Which engine did you use for the film?");
        var anonymous = Add(FeedbackKind.PrivateNote, "", null, "No address, just a thought.");

        Check.Section("Feedback / the people who left an address");

        var authors = new ListFeedbackAuthorsHandler(w.Feedback, w.Portfolios);
        Check.Fails(await authors.Handle(new ListFeedbackAuthorsQuery(stranger.Id.Value, portfolio.Id.Value), default),
            "portfolio.forbidden", "somebody else's list of strangers' addresses is refused");

        var people = (await authors.Handle(new ListFeedbackAuthorsQuery(owner.Id.Value, portfolio.Id.Value), default)).Value;
        Check.True(people.Count == 3, $"one row a person, and none for feedback with no address ({people.Count})");
        var recruiter = people.Single(p => p.Email == "recruiter@example.com");
        Check.True(recruiter.Count == 2 && recruiter.Name == "R. Recruiter" && recruiter.LatestAt == later.SubmittedAt,
            "two notes from one address, however it was capitalised, under the name they last gave");
        Check.True(people[0].Email == "dato@example.com" && people[^1].Email == "nino@example.com",
            "newest first");

        Check.Section("Feedback / a private note is handled, not published");

        var moderate = new ModerateFeedbackHandler(w.Feedback, w.Portfolios, w.Uow, w.Clock);
        Check.Fails(await moderate.Handle(new ModerateFeedbackCommand(owner.Id.Value, note.Id.Value, true, null), default),
            "feedback.private_note", "approving a private note would publish words written to the owner alone");
        Check.Fails(await moderate.Handle(new ModerateFeedbackCommand(owner.Id.Value, note.Id.Value, false, "no"), default),
            "feedback.private_note", "and rejecting one would judge it");

        var handled = new MarkFeedbackHandledHandler(w.Feedback, w.Portfolios, w.Uow, w.Clock);
        var reopen = new ReopenFeedbackHandler(w.Feedback, w.Portfolios, w.Uow);
        Check.Fails(await handled.Handle(new MarkFeedbackHandledCommand(stranger.Id.Value, note.Id.Value), default),
            "portfolio.forbidden", "only the owner deals with the owner's notes");
        Check.Fails(await handled.Handle(new MarkFeedbackHandledCommand(owner.Id.Value, nino.Id.Value), default),
            "feedback.not_private", "a testimonial is moderated, not marked handled");
        Check.Ok(await handled.Handle(new MarkFeedbackHandledCommand(owner.Id.Value, note.Id.Value), default),
            "the owner marks the note handled");
        Check.True(note.Status == ModerationStatus.Handled && note.HandledAt == w.Clock.UtcNow,
            "out of the open queue, with when");
        Check.Fails(await handled.Handle(new MarkFeedbackHandledCommand(owner.Id.Value, note.Id.Value), default),
            "feedback.not_pending", "and not twice");
        Check.Ok(await reopen.Handle(new ReopenFeedbackCommand(owner.Id.Value, note.Id.Value), default),
            "handled too soon, it is opened again");
        Check.True(note.Status == ModerationStatus.Pending && note.HandledAt is null, "and is open as it was");
        Check.Fails(await reopen.Handle(new ReopenFeedbackCommand(owner.Id.Value, note.Id.Value), default),
            "feedback.not_handled", "opening what is open is refused");

        var listed = await new ListFeedbackHandler(w.Feedback, w.Portfolios, w.Work).Handle(
            new ListFeedbackQuery(owner.Id.Value, portfolio.Id.Value, "Handled", null, null), default);
        Check.True(listed.IsSuccess, "the list filters by the new status like any other");

        Check.Section("Feedback / answered privately, by email");

        var status = new Status { Email = false };
        var answer = new AnswerFeedbackHandler(w.Feedback, w.Portfolios, w.Uow, status, w.Clock);

        Check.Fails(await answer.Handle(new AnswerFeedbackCommand(owner.Id.Value, note.Id.Value, "Thanks - let's talk."), default),
            "notification.email_not_configured", "with no email on the server there is no answering, and it says so");
        Check.Fails(await answer.Handle(new AnswerFeedbackCommand(owner.Id.Value, anonymous.Id.Value, "Hello"), default),
            "feedback.no_author_email", "a note left with no address has nowhere to send an answer");
        Check.Fails(await answer.Handle(new AnswerFeedbackCommand(owner.Id.Value, nino.Id.Value, "Thank you"), default),
            "feedback.not_private", "a testimonial is answered in public, with a reply");

        status.Email = true;
        Check.Fails(await answer.Handle(new AnswerFeedbackCommand(owner.Id.Value, note.Id.Value, "  "), default),
            "feedback.answer_invalid", "an empty answer is refused");
        Check.Ok(await answer.Handle(new AnswerFeedbackCommand(owner.Id.Value, note.Id.Value, "Thanks - let's talk next week."), default),
            "with email configured, the owner answers the note");

        var raised = note.DomainEvents.OfType<FeedbackAnswered>().SingleOrDefault();
        Check.True(raised is { To: "recruiter@example.com", Body: "Thanks - let's talk next week." },
            "the answer is queued to the address the author gave, in the owner's words");
        Check.True(note.AnsweredAt == w.Clock.UtcNow && note.Answer == "Thanks - let's talk next week."
                   && note.Status == ModerationStatus.Handled,
            "the note records that it was answered, and answering it is dealing with it");

        Check.Ok(await answer.Handle(new AnswerFeedbackCommand(owner.Id.Value, question.Id.Value, "Unreal, mostly."), default),
            "a question is answered the same way");
        Check.True(question.Status == ModerationStatus.Pending,
            "but stays open, since it may still go on the page with a public reply");

        var dto = Folio.Application.Contracts.EngagementProjection.ToAdmin(note);
        Check.True(dto.AnsweredAt == note.AnsweredAt && dto.Answer == note.Answer && dto.HandledAt == note.HandledAt,
            "the admin view carries when and what was answered, and when it was handled");

        Check.Section("Notifications / a test through each channel");

        var settings = new Settings();
        var telegram = new Recorder(Channel.Telegram);
        var email = new Recorder(Channel.Email);
        var everything = new Status { Email = true, Telegram = true, Sms = false, WebPush = true };
        var test = new SendTestNotificationHandler(w.Portfolios, w.Users, settings, everything,
            new INotificationSender[] { telegram, email });

        Check.Fails(await test.Handle(new SendTestNotificationCommand(stranger.Id.Value, portfolio.Id.Value, "Email"), default),
            "portfolio.forbidden", "only the owner tests the owner's channels");
        Check.Fails(await test.Handle(new SendTestNotificationCommand(owner.Id.Value, portfolio.Id.Value, "Pigeon"), default),
            "notification.channel", "a channel that does not exist is refused");
        Check.Fails(await test.Handle(new SendTestNotificationCommand(owner.Id.Value, portfolio.Id.Value, "Sms"), default),
            "notification.sms_not_configured", "a channel this server lacks is named in the refusal");
        Check.Fails(await test.Handle(new SendTestNotificationCommand(owner.Id.Value, portfolio.Id.Value, "Telegram"), default),
            "notification.no_address", "a channel with nowhere to send on this portfolio says so");

        var mailed = await test.Handle(new SendTestNotificationCommand(owner.Id.Value, portfolio.Id.Value, "email"), default);
        Check.True(mailed.IsSuccess && mailed.Value is { Channel: "Email", Delivered: 1 }
                   && email.Sent.Single().Address == "messaging-owner@example.com",
            "an email test goes to the owner's own address, now");

        var connected = NotificationSettings.Create(portfolio.Id).Value;
        connected.ConnectTelegram("424242");
        settings.Row = connected;
        var pinged = await test.Handle(new SendTestNotificationCommand(owner.Id.Value, portfolio.Id.Value, "Telegram"), default);
        Check.True(pinged.IsSuccess && telegram.Sent.Single().Address == "424242",
            "a Telegram test goes to the connected chat");

        telegram.Fail = true;
        Check.Fails(await test.Handle(new SendTestNotificationCommand(owner.Id.Value, portfolio.Id.Value, "Telegram"), default),
            "telegram.refused", "and a provider's refusal comes back as the provider's own error");

        everything.Telegram = false;
        Check.Fails(await test.Handle(new SendTestNotificationCommand(owner.Id.Value, portfolio.Id.Value, "Telegram"), default),
            "notification.telegram_not_configured", "and a server without a bot token says that is what is missing");
        everything.Telegram = true;

        Check.Fails(await test.Handle(new SendTestNotificationCommand(owner.Id.Value, portfolio.Id.Value, "WebPush"), default),
            "notification.webpush_not_configured",
            "a channel the server claims but holds no sender for is refused as not configured");

        Check.Section("Feedback / a rating belongs to a testimonial");

        var rated = FeedbackPolicy.Default with { RequiresRating = true, RequiresApproval = true };
        var anyone = Author.Create("Visitor", EmailAddress.Create("v@example.com").Value).Value;
        Check.Ok(Feedback.Submit(portfolio.Id, rated, FeedbackTarget.ForPortfolio(), FeedbackKind.PrivateNote, anyone, null,
                FeedbackBody.Create("A note, not a review.").Value, w.Clock),
            "a private note needs no stars even when the policy asks for ratings");
        Check.Ok(Feedback.Submit(portfolio.Id, rated, FeedbackTarget.ForPortfolio(), FeedbackKind.Question, anyone, null,
                FeedbackBody.Create("A question, not a review.").Value, w.Clock),
            "nor does a question");
        Check.Fails(Feedback.Submit(portfolio.Id, rated, FeedbackTarget.ForPortfolio(), FeedbackKind.Testimonial, anyone, null,
                FeedbackBody.Create("Great work all round.").Value, w.Clock),
            "feedback.rating_required", "a testimonial still does");
    }

    private sealed class Status : IIntegrationStatus
    {
        public bool Email { get; set; }
        public bool Telegram { get; set; }
        public bool Sms { get; set; }
        public bool WebPush { get; set; }

        public IntegrationsDto Read() => new(new[]
        {
            new ChannelStatusDto("Telegram", Telegram), new ChannelStatusDto("Email", Email),
            new ChannelStatusDto("Sms", Sms), new ChannelStatusDto("WebPush", WebPush),
        }, false, false, null);
    }

    private sealed class Settings : INotificationSettingsRepository
    {
        public NotificationSettings? Row { get; set; }

        public Task<NotificationSettings?> ForPortfolio(PortfolioId portfolioId, CancellationToken ct) =>
            Task.FromResult(Row);

        public void Add(NotificationSettings settings) => Row = settings;
    }

    private sealed class Recorder : INotificationSender
    {
        public Recorder(Channel channel) => Channel = channel;

        public Channel Channel { get; }
        public bool Fail { get; set; }
        public List<(string Address, string Subject, string Body)> Sent { get; } = new();

        public Task<Result> Send(string address, string subject, string body, CancellationToken ct)
        {
            if (Fail) return Task.FromResult(Result.Fail(new Error("telegram.refused", "Forbidden: bot was blocked")));
            Sent.Add((address, subject, body));
            return Task.FromResult(Result.Ok());
        }
    }
}
