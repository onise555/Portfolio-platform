using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Feedbacks;

/// <summary>
/// Everybody who left feedback with an address, one row each.
///
/// <para>The export and erasure routes take an email, and an owner handling a request by email
/// had to type the address in from memory - where one wrong letter answers "we hold nothing about
/// you" to somebody they do hold things about. A list to pick from removes the typo. Owner-only,
/// for the reason the two routes it feeds are: it is a list of strangers' addresses.</para>
///
/// <para>Grouped by address case-insensitively, the way the export matches. The name shown is
/// the most recent one the person gave, because people sign the same address differently over
/// time and the latest is the one the owner is likely to recognise. Newest first. Feedback left
/// with no address has no person to pick and is not listed.</para>
/// </summary>
public sealed record ListFeedbackAuthorsQuery(Guid ActorId, Guid PortfolioId)
    : IQuery<IReadOnlyList<FeedbackAuthorDto>>;

public sealed class ListFeedbackAuthorsHandler
    : IQueryHandler<ListFeedbackAuthorsQuery, IReadOnlyList<FeedbackAuthorDto>>
{
    private readonly IFeedbackRepository _feedback;
    private readonly IPortfolioRepository _portfolios;

    public ListFeedbackAuthorsHandler(IFeedbackRepository feedback, IPortfolioRepository portfolios)
    {
        _feedback = feedback;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<FeedbackAuthorDto>>> Handle(
        ListFeedbackAuthorsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<FeedbackAuthorDto>>.Fail(portfolio.Error);

        var all = await _feedback.ListAll(portfolio.Value.Id, ct);

        return Result<IReadOnlyList<FeedbackAuthorDto>>.Ok(all
            .Where(f => f.Author.Email is not null)
            .GroupBy(f => f.Author.Email!.Value, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var latest = g.OrderByDescending(f => f.SubmittedAt).First();
                return new FeedbackAuthorDto(g.Key, latest.Author.DisplayName, g.Count(), latest.SubmittedAt);
            })
            .OrderByDescending(a => a.LatestAt)
            .ThenBy(a => a.Email, StringComparer.Ordinal)
            .ToList());
    }
}
