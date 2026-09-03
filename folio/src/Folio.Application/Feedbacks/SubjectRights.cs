using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Domain.Common;
using Folio.Domain.Feedbacks;

namespace Folio.Application.Feedbacks;

/// <summary>
/// What a person who left feedback here can ask for, and get.
///
/// <para>ARCHITECTURE's security registry names this and marks it missing: <em>GDPR export /
/// delete — for the feedback author</em>. A testimonial carries a display name, an email address
/// and a line about who the person is; that is personal data belonging to somebody who is not the
/// owner of this site, and it is kept indefinitely. <see cref="Feedback.Withdraw"/> deliberately
/// does not touch it - "the record and its reason survive, which matters when the person who left
/// it asks why it disappeared" - which is right for withdrawal and is not erasure.</para>
///
/// <para><b>Why the owner acts, not the author.</b> Feedback is almost always left anonymously:
/// there is no account, so there is nobody to authenticate and no way to build a self-service
/// portal that is not itself a way to read strangers' email addresses out of the database. The
/// request arrives the way it arrives in real life - as an email to the site owner - and these
/// are what the owner uses to honour it. The alternative, a token emailed to the address, needs
/// mail infrastructure that is deliberately outside v1.</para>
///
/// <para><b>Why erasure deletes rather than anonymises.</b> Blanking the name and email would
/// leave the body, and a testimonial body is frequently self-identifying - "we hired Onise at
/// Acme and he shipped in six weeks" names its author to anyone who was there. An erasure that
/// leaves behind a paragraph the person can still be recognised from is not an erasure. This
/// follows <c>DeletePortfolio</c>'s reasoning exactly: delete has to mean gone.</para>
/// </summary>
public sealed record ExportFeedbackAuthorQuery(Guid ActorId, Guid PortfolioId, string Email)
    : IQuery<FeedbackAuthorExportDto>;

/// <summary>One person's complete record, in the form it would be handed over in.</summary>
public sealed record FeedbackAuthorExportDto(
    string Email, int Count, IReadOnlyList<FeedbackAuthorEntryDto> Entries);

public sealed record FeedbackAuthorEntryDto(
    Guid FeedbackId, string Kind, string Status, string DisplayName, string? Context,
    int? Rating, string Body, string? Reply, DateTimeOffset SubmittedAt,
    DateTimeOffset? ConsentedAt, bool Imported);

public sealed class ExportFeedbackAuthorHandler
    : IQueryHandler<ExportFeedbackAuthorQuery, FeedbackAuthorExportDto>
{
    private readonly IFeedbackRepository _feedback;
    private readonly IPortfolioRepository _portfolios;

    public ExportFeedbackAuthorHandler(IFeedbackRepository feedback, IPortfolioRepository portfolios)
    {
        _feedback = feedback;
        _portfolios = portfolios;
    }

    public async Task<Result<FeedbackAuthorExportDto>> Handle(
        ExportFeedbackAuthorQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<FeedbackAuthorExportDto>.Fail(portfolio.Error);

        var email = EmailAddress.Create(q.Email);
        if (email.IsFailure) return Result<FeedbackAuthorExportDto>.Fail(email.Error);

        var matches = await Matching(portfolio.Value.Id, email.Value, ct);

        // An empty result is a successful answer, not a 404. "We hold nothing about you" is a
        // valid response to a subject access request and the one the owner has to be able to give.
        return Result<FeedbackAuthorExportDto>.Ok(new FeedbackAuthorExportDto(
            email.Value.Value,
            matches.Count,
            matches.Select(f => new FeedbackAuthorEntryDto(
                f.Id.Value, f.Kind.ToString(), f.Status.ToString(), f.Author.DisplayName,
                f.Author.Context, f.Rating?.Value, f.Body.Value, f.Reply?.Text, f.SubmittedAt,
                f.ConsentedAt, f.Source == FeedbackSource.Imported)).ToList()));
    }

    private async Task<IReadOnlyList<Feedback>> Matching(
        PortfolioId portfolioId, EmailAddress email, CancellationToken ct) =>
        (await _feedback.ListAll(portfolioId, ct))
            .Where(f => f.Author.Email is { } held
                        && string.Equals(held.Value, email.Value, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.SubmittedAt)
            .ToList();
}

/// <summary>
/// Erasure. Returns how many records went, because the owner has to be able to tell the person
/// what was done and a silent success tells them nothing.
/// </summary>
public sealed record EraseFeedbackAuthorCommand(Guid ActorId, Guid PortfolioId, string Email)
    : ICommand<int>;

public sealed class EraseFeedbackAuthorHandler : ICommandHandler<EraseFeedbackAuthorCommand, int>
{
    private readonly IFeedbackRepository _feedback;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public EraseFeedbackAuthorHandler(
        IFeedbackRepository feedback, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _feedback = feedback;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<int>> Handle(EraseFeedbackAuthorCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<int>.Fail(portfolio.Error);

        var email = EmailAddress.Create(c.Email);
        if (email.IsFailure) return Result<int>.Fail(email.Error);

        var matches = (await _feedback.ListAll(portfolio.Value.Id, ct))
            .Where(f => f.Author.Email is { } held
                        && string.Equals(held.Value, email.Value.Value, StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var record in matches)
            _feedback.Remove(record);

        // Saved even when nothing matched, so the audit trail records that the request was
        // received and answered rather than only that something was deleted.
        await _uow.SaveChangesAsync(ct);
        return Result<int>.Ok(matches.Count);
    }
}
