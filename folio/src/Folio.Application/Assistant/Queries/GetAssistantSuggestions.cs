using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;

namespace Folio.Application.Assistant;

/// <param name="Language">The reader's language ("ka" or "en"); anything else is English.</param>
public sealed record GetAssistantSuggestionsQuery(string PortfolioSlug, string? Language = null) : IQuery<AssistantSuggestionsDto>;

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
        // Asked in the reader's language; names stay as they are written - a company, a face.
        var ka = string.Equals(q.Language, "ka", StringComparison.Ordinal);

        var latestRole = portfolio.Experience.OrderByDescending(e => e.Period.Start).FirstOrDefault();
        if (latestRole is not null)
            questions.Add(ka ? $"რას აკეთებდით {latestRole.Company}-ში?" : $"What did you do at {latestRole.Company}?");

        var work = await _work.ListAll(portfolio.Id, publishedOnly: true, ct);
        var latestPiece = work.OrderByDescending(w => w.PublishedAt ?? DateTimeOffset.MinValue).FirstOrDefault();
        if (latestPiece is not null)
        {
            // The piece's Georgian title when the owner translated it.
            var title = ka
                ? latestPiece.Translations.FirstOrDefault(t => string.Equals(t.Language, "ka", StringComparison.Ordinal))?.Title ?? latestPiece.Title
                : latestPiece.Title;
            questions.Add(ka ? $"რაზეა {title}?" : $"What is {title} about?");
        }

        questions.Add(portfolio.Profile.Availability == AvailabilityStatus.OpenToWork
            ? (ka ? "ახალი სამუშაოსთვის ღია ხართ?" : "Are you open to work?")
            : (ka ? "ახლა რაზე მუშაობთ?" : "What are you working on now?"));

        // The second face is the one a reader who arrived on the default did not see.
        var otherFace = portfolio.Professions.FirstOrDefault(p => !p.IsDefault);
        if (otherFace is not null)
            questions.Add(ka ? $"მაჩვენეთ {otherFace.Title} ნამუშევრები" : $"Show me the {otherFace.Title} work");

        return Result<AssistantSuggestionsDto>.Ok(new AssistantSuggestionsDto(
            questions.Distinct(StringComparer.Ordinal).Take(Max).ToList()));
    }
}
