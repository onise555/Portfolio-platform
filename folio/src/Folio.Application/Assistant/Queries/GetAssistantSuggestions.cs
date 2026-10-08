using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;

namespace Folio.Application.Assistant;

public sealed record GetAssistantSuggestionsQuery(string PortfolioSlug) : IQuery<AssistantSuggestionsDto>;

/// <summary>
/// Up to four openers, in a fixed order of usefulness: the latest role, the latest piece, the
/// availability, and a second face when there is one. Each is built only from a record that
/// exists, so a prototype portfolio with one piece and no history still gets honest chips rather
/// than questions it cannot answer. Deterministic on purpose - the same site offers the same
/// openers to everyone, and a cached answer is a correct one.
/// </summary>
public sealed class GetAssistantSuggestionsHandler : IQueryHandler<GetAssistantSuggestionsQuery, AssistantSuggestionsDto>
{
    public const int Max = 4;

    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;

    public GetAssistantSuggestionsHandler(IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<AssistantSuggestionsDto>> Handle(GetAssistantSuggestionsQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<AssistantSuggestionsDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var questions = new List<string>(Max);

        var latestRole = portfolio.Experience.OrderByDescending(e => e.Period.Start).FirstOrDefault();
        if (latestRole is not null)
            questions.Add($"What did you do at {latestRole.Company}?");

        var work = await _work.ListAll(portfolio.Id, publishedOnly: true, ct);
        var latestPiece = work.OrderByDescending(w => w.PublishedAt ?? DateTimeOffset.MinValue).FirstOrDefault();
        if (latestPiece is not null)
            questions.Add($"What is {latestPiece.Title} about?");

        questions.Add(portfolio.Profile.Availability == AvailabilityStatus.OpenToWork
            ? "Are you open to work?"
            : "What are you working on now?");

        // The second face is the one a reader who arrived on the default did not see.
        var otherFace = portfolio.Professions.FirstOrDefault(p => !p.IsDefault);
        if (otherFace is not null)
            questions.Add($"Show me the {otherFace.Title} work");

        return Result<AssistantSuggestionsDto>.Ok(new AssistantSuggestionsDto(
            questions.Distinct(StringComparer.Ordinal).Take(Max).ToList()));
    }
}
