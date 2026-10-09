using Folio.Application.Contracts;
using Folio.Application.Feedbacks;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.TestKit;

namespace Folio.Application.Tests;

/// <summary>
/// A note from the Contact page says which of the owner's faces it is about - the sheet's
/// "What is it about?" - and the owner reads that on the note. "Something else" is a note about
/// no face in particular; a face the owner does not have is refused rather than stored.
/// </summary>
public static class ContactNoteUseCaseTests
{
    public static async Task Run()
    {
        var w = new TestWorld();

        var owner = Some.User().WithEmail("contact-owner@example.com").Build();
        w.Users.Items[owner.Id] = owner;
        var portfolio = Some.Portfolio().OwnedBy(owner.Id).At("contact-note").Published(w.Clock).Build();
        w.Portfolios.Items[portfolio.Id] = portfolio;

        Check.Section("Contact / a note says which face it is about");

        Check.Ok(portfolio.ReplaceProfessions(new[]
        {
            Profession.Create(Slug.Create("backend").Value, "Backend engineer", null, new[] { DisciplineId.New() }, true).Value,
            Profession.Create(Slug.Create("film").Value, "AI filmmaker", null, new[] { DisciplineId.New() }, false).Value,
        }, w.Clock), "the owner has two faces");

        var submit = new SubmitFeedbackHandler(w.Portfolios, w.Feedback, w.Uow, w.Clock);

        Check.Fails(await submit.Handle(new SubmitFeedbackCommand(portfolio.Id.Value, null, "PrivateNote",
                "Nino", "nino@example.com", null, null, "A short film for our launch in May.", Face: "pottery"), default),
            "feedback.face_unknown", "a face the owner does not have is refused");

        var sent = await submit.Handle(new SubmitFeedbackCommand(portfolio.Id.Value, null, "PrivateNote",
            "Nino", "nino@example.com", null, null, "A short film for our launch in May.", Face: "film"), default);
        Check.True(sent.IsSuccess && w.Feedback.Items.Values.Single(f => f.Id.Value == sent.Value).Target.Face is "film",
            "one of the owner's faces is kept on the note");
        var read = await new GetFeedbackHandler(w.Feedback, w.Portfolios, w.Work)
            .Handle(new GetFeedbackQuery(owner.Id.Value, sent.Value), default);
        Check.True(read.IsSuccess && read.Value is { Face: "film", FaceTitle: "AI filmmaker" },
            "and the owner reads it back by the face's own title");

        var plain = await submit.Handle(new SubmitFeedbackCommand(portfolio.Id.Value, null, "PrivateNote",
            "Nino", "nino@example.com", null, null, "Something else entirely: a talk in June."), default);
        Check.True(plain.IsSuccess && w.Feedback.Items.Values.Single(f => f.Id.Value == plain.Value).Target.Face is null,
            "and Something else is a note about no face in particular");
    }
}
