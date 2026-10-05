using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Work;

/// <summary>
/// What to read next, chosen by <em>inverted</em> similarity.
///
/// <para>An ordinary related-content algorithm finds what is alike, and at the end of a backend
/// case study it puts three more backend projects. ARCHITECTURE 02.3 wants the opposite: a
/// different discipline is <b>rewarded, not penalised</b>, because the argument this portfolio
/// makes is that one engineer did all three - and that argument is made by the reader arriving
/// somewhere they did not expect.</para>
///
/// <para>The last rule is a constraint rather than a preference: if published work exists in
/// another discipline, at least one result comes from one. A scoring function alone would produce
/// an all-backend list whenever the backend happened to share more tags, which is exactly the
/// silo the rule exists to prevent.</para>
/// </summary>
/// <summary><paramref name="Language"/> is the language the cards are read in; null is each piece's own.</summary>
public sealed record RelatedWorkQuery(string PortfolioSlug, string WorkSlug, int? Limit, string? Language = null)
    : IQuery<IReadOnlyList<RelatedWorkDto>>;

public sealed class RelatedWorkHandler : IQueryHandler<RelatedWorkQuery, IReadOnlyList<RelatedWorkDto>>
{
    public const int DefaultLimit = 3;
    public const int MaxLimit = 10;

    // ARCHITECTURE 02.3, unchanged. A thread is the strongest signal because it is the one an
    // author asserted deliberately; a tag is the weakest because it is the cheapest to add.
    private const int ThreadWeight = 5;
    private const int TechnologyWeight = 3;
    private const int TagWeight = 1;
    private const int CrossDisciplineBonus = 4;
    private const int SameDisciplineRepeatPenalty = 2;

    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;

    public RelatedWorkHandler(IPortfolioRepository portfolios, IWorkItemRepository work)
    {
        _portfolios = portfolios;
        _work = work;
    }

    public async Task<Result<IReadOnlyList<RelatedWorkDto>>> Handle(
        RelatedWorkQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != Domain.Work.PublicationState.Published)
            return Result<IReadOnlyList<RelatedWorkDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        var source = await _work.GetBySlug(portfolio.Id, q.WorkSlug, ct);
        if (source is null || source.State != Domain.Work.PublicationState.Published)
            return Result<IReadOnlyList<RelatedWorkDto>>.Fail(ApplicationErrors.WorkNotFound);

        var limit = Math.Clamp(q.Limit ?? DefaultLimit, 1, MaxLimit);

        // Counted in SQL against the projection tables - the whole reason those tables exist.
        var candidates = await _work.FindRelated(portfolio.Id, source.Id, ct);
        if (candidates.Count == 0) return Result<IReadOnlyList<RelatedWorkDto>>.Ok([]);

        var sourceDisciplines = source.Disciplines.ToHashSet();
        var picked = new List<RelatedWorkDto>();
        var takenFromSameDiscipline = 0;

        var remaining = candidates.ToList();

        while (picked.Count < limit && remaining.Count > 0)
        {
            var best = remaining
                .Select(c => (Candidate: c, Score: Score(c, sourceDisciplines, takenFromSameDiscipline)))
                .OrderByDescending(x => x.Score)
                .ThenByDescending(x => x.Candidate.PublishedAt)
                .First();

            // Scored one at a time rather than sorted once, because the penalty for repeating a
            // discipline depends on what has already been picked. A single sort could not see it.
            picked.Add(Describe(best.Candidate, sourceDisciplines, best.Score));

            if (!IsCrossDiscipline(best.Candidate, sourceDisciplines)) takenFromSameDiscipline++;

            remaining.Remove(best.Candidate);
        }

        // The constraint. Applied after scoring rather than inside it: a bonus can be outweighed,
        // and this must not be.
        // The best cross-discipline candidate, not the first one found. Substituting an
        // arbitrary item would satisfy the rule and defeat its purpose: the reader is supposed to
        // be shown the most relevant thing from elsewhere, not merely something.
        var crossAvailable = candidates
            .Where(c => IsCrossDiscipline(c, sourceDisciplines))
            .OrderByDescending(c => Score(c, sourceDisciplines, takenFromSameDiscipline))
            .ThenByDescending(c => c.PublishedAt)
            .FirstOrDefault();

        if (crossAvailable is not null && !picked.Any(p => p.IsCrossDiscipline))
        {
            // Replace the weakest same-discipline pick rather than appending, so the requested
            // limit is still the limit.
            picked.RemoveAt(picked.Count - 1);
            picked.Add(Describe(crossAvailable, sourceDisciplines,
                Score(crossAvailable, sourceDisciplines, takenFromSameDiscipline)));
        }

        // Last, so the choosing never depends on the language it is read in.
        var code = (q.Language ?? string.Empty).Trim().ToLowerInvariant();
        if (code.Length > 0)
        {
            var byId = candidates.ToDictionary(c => c.WorkItemId.Value);
            picked = picked.Select(p =>
                byId.GetValueOrDefault(p.Id)?.Translations?.FirstOrDefault(t => string.Equals(t.Language, code, StringComparison.Ordinal))
                    is { } t
                    ? p with { Title = t.Title, Summary = t.Summary }
                    : p).ToList();
        }

        return Result<IReadOnlyList<RelatedWorkDto>>.Ok(picked);
    }

    private static int Score(
        RelatedCandidate c, IReadOnlySet<DisciplineId> sourceDisciplines, int alreadySameDiscipline) =>
        (ThreadWeight * c.SharedThreads)
        + (TechnologyWeight * c.SharedTechnologies)
        + (TagWeight * c.SharedTags)
        + (IsCrossDiscipline(c, sourceDisciplines) ? CrossDisciplineBonus : 0)
        - (SameDisciplineRepeatPenalty * (IsCrossDiscipline(c, sourceDisciplines) ? 0 : alreadySameDiscipline));

    /// <summary>
    /// True when the candidate brings a discipline the source does not have. Not "has a different
    /// one": an item filed under both backend and games is not a change of subject for a backend
    /// reader, and counting it as one would satisfy the rule without doing what it is for.
    /// </summary>
    private static bool IsCrossDiscipline(RelatedCandidate c, IReadOnlySet<DisciplineId> source) =>
        c.Disciplines.Any(d => !source.Contains(d));

    private static RelatedWorkDto Describe(
        RelatedCandidate c, IReadOnlySet<DisciplineId> sourceDisciplines, int score)
    {
        // The reason is part of the answer. ARCHITECTURE: "not a grid of everything - two,
        // explained by why they are here."
        var reasons = new List<string>();

        if (c.SharedThreads > 0) reasons.Add(c.SharedThreads == 1 ? "the same throughline" : $"{c.SharedThreads} throughlines in common");
        if (c.SharedTechnologies > 0) reasons.Add(c.SharedTechnologies == 1 ? "a technology in common" : $"{c.SharedTechnologies} technologies in common");
        if (c.SharedTags > 0) reasons.Add(c.SharedTags == 1 ? "a tag in common" : $"{c.SharedTags} tags in common");
        if (IsCrossDiscipline(c, sourceDisciplines)) reasons.Add("a different discipline");

        return new RelatedWorkDto(
            c.WorkItemId.Value, c.Title, c.Slug, c.Summary,
            IsCrossDiscipline(c, sourceDisciplines),
            score,
            reasons.Count > 0 ? string.Join(", ", reasons) : "recently published",
            c.Cover is { } cover
                ? new CoverImageDto(cover.Id, cover.StorageKey, cover.AltText, cover.Width, cover.Height, cover.Placeholder)
                : null);
    }
}
