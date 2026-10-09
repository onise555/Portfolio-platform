using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;

namespace Folio.Application.Feedbacks;

public sealed record SubmitFeedbackCommand(
    Guid PortfolioId, Guid? WorkItemId, string Kind, string? AuthorName, string? AuthorEmail,
    string? AuthorContext, int? Rating, string Body,
    bool ConsentsToPublication = false,
    // Where it came from, from the headers the edge and the browser send; never an address.
    string? Country = null, string? Referer = null, string? OwnHost = null,
    // Which of the owner's faces it is about, by slug; null for something else.
    string? Face = null) : ICommand<Guid>;

/// <summary>Public. The portfolio's own policy decides whether it lands pending or published.</summary>
public sealed class SubmitFeedbackHandler : ICommandHandler<SubmitFeedbackCommand, Guid>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IFeedbackRepository _feedback;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public SubmitFeedbackHandler(
        IPortfolioRepository portfolios, IFeedbackRepository feedback, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _feedback = feedback;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<Guid>> Handle(SubmitFeedbackCommand c, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetById(new PortfolioId(c.PortfolioId), ct);
        if (portfolio is null) return Result<Guid>.Fail(ApplicationErrors.PortfolioNotFound);

        // One of this owner's faces, or none: a slug the portfolio does not have would be a topic
        // the owner never offered, stored and then shown to them as if they had.
        var face = string.IsNullOrWhiteSpace(c.Face) ? null : c.Face.Trim();
        if (face is not null && portfolio.Professions.All(p => !string.Equals(p.Slug.Value, face, StringComparison.Ordinal)))
            return Result<Guid>.Fail(new Error("feedback.face_unknown", "That is not one of this portfolio's faces."));

        var built = FeedbackInput.Build(c.Kind, c.AuthorName, c.AuthorEmail, c.AuthorContext, c.Rating, c.Body, c.WorkItemId, face);
        if (built.IsFailure) return Result<Guid>.Fail(built.Error);

        var input = built.Value;
        var feedback = Feedback.Submit(portfolio.Id, portfolio.FeedbackPolicy, input.Target, input.Kind,
            input.Author, input.Rating, input.Body, _clock, c.ConsentsToPublication,
            origin: FeedbackOrigin.From(c.Country, c.Referer, c.OwnHost));
        if (feedback.IsFailure) return Result<Guid>.Fail(feedback.Error);

        _feedback.Add(feedback.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(feedback.Value.Id.Value);
    }
}

public sealed record ImportTestimonialCommand(
    Guid ActorId, Guid PortfolioId, Guid? WorkItemId, string? AuthorName, string? AuthorContext,
    int? Rating, string Body, DateTimeOffset? OriginalDate) : ICommand<Guid>;

/// <summary>
/// Owner-only. Testimonials collected elsewhere (Upwork, email) enter already published and
/// flagged Imported — they were never moderated here and should not pretend otherwise.
/// </summary>
public sealed class ImportTestimonialHandler : ICommandHandler<ImportTestimonialCommand, Guid>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IFeedbackRepository _feedback;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public ImportTestimonialHandler(
        IPortfolioRepository portfolios, IFeedbackRepository feedback, IUnitOfWork uow, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _feedback = feedback;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<Guid>> Handle(ImportTestimonialCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<Guid>.Fail(portfolio.Error);

        var built = FeedbackInput.Build("Testimonial", c.AuthorName, null, c.AuthorContext, c.Rating, c.Body, c.WorkItemId);
        if (built.IsFailure) return Result<Guid>.Fail(built.Error);

        var input = built.Value;
        var imported = Feedback.Import(portfolio.Value.Id, input.Target, input.Kind,
            input.Author, input.Rating, input.Body, _clock, c.OriginalDate);
        if (imported.IsFailure) return Result<Guid>.Fail(imported.Error);

        _feedback.Add(imported.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(imported.Value.Id.Value);
    }
}

internal sealed record FeedbackInput(
    FeedbackKind Kind, Author Author, Rating? Rating, FeedbackBody Body, FeedbackTarget Target)
{
    public static Result<FeedbackInput> Build(
        string kind, string? authorName, string? authorEmail, string? authorContext,
        int? rating, string body, Guid? workItemId, string? face = null)
    {
        var parsedKind = Mapping.ToEnum<FeedbackKind>(kind, "feedback.kind");
        if (parsedKind.IsFailure) return Result<FeedbackInput>.Fail(parsedKind.Error);

        var email = Mapping.Optional(authorEmail, EmailAddress.Create);
        if (email.IsFailure) return Result<FeedbackInput>.Fail(email.Error);

        var author = Author.Create(authorName, email.Value, null, authorContext);
        if (author.IsFailure) return Result<FeedbackInput>.Fail(author.Error);

        Rating? parsedRating = null;
        if (rating is { } value)
        {
            var r = Domain.Feedbacks.Rating.Create(value);
            if (r.IsFailure) return Result<FeedbackInput>.Fail(r.Error);
            parsedRating = r.Value;
        }

        var parsedBody = FeedbackBody.Create(body);
        if (parsedBody.IsFailure) return Result<FeedbackInput>.Fail(parsedBody.Error);

        // A note about a piece names its piece; the face is what a note about the portfolio names.
        var target = workItemId is { } id
            ? FeedbackTarget.ForWorkItem(new WorkItemId(id))
            : FeedbackTarget.ForPortfolio(face);

        return Result<FeedbackInput>.Ok(
            new FeedbackInput(parsedKind.Value, author.Value, parsedRating, parsedBody.Value, target));
    }
}
