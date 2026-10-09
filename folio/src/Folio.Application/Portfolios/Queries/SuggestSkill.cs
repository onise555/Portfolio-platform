using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Application.Portfolios;

/// <summary>
/// What a skill would say if it were written from the portfolio itself: the owner picks a
/// technology and the editor fills the rest from what is already there - the pieces whose code
/// names it as their evidence, their practices as the skill's, how many there are as its tier and
/// a level, and the jobs that list it. A suggestion: the owner reads it and changes what is wrong.
/// Owner only - the skills are the owner's.
/// </summary>
public sealed record SuggestSkillQuery(Guid ActorId, Guid PortfolioId, Guid TechnologyId) : IQuery<SkillSuggestionDto>;

public sealed class SuggestSkillHandler : IQueryHandler<SuggestSkillQuery, SkillSuggestionDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly ITechnologyRepository? _technologies;
    private readonly IToolRepository? _tools;

    public SuggestSkillHandler(IPortfolioRepository portfolios, IWorkItemRepository work,
        ITechnologyRepository? technologies = null, IToolRepository? tools = null)
    {
        _portfolios = portfolios;
        _work = work;
        _technologies = technologies;
        _tools = tools;
    }

    public async Task<Result<SkillSuggestionDto>> Handle(SuggestSkillQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<SkillSuggestionDto>.Fail(portfolio.Error);

        var technology = new TechnologyId(q.TechnologyId);

        // A piece uses it when its code names it - and, by the same name, when a game is built in
        // it ("Unity 6") or a film or a design was made with it as a tool ("Midjourney"): the
        // engine is a word on the game and the tools a vocabulary of their own.
        var name = _technologies is null ? null : (await _technologies.GetById(technology, ct))?.Name;
        var tools = name is null || _tools is null
            ? new HashSet<ToolId>()
            : (await _tools.List(ct)).Where(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)).Select(t => t.Id).ToHashSet();
        bool Uses(WorkItem w) =>
            w.Facet<CodeFacet>()?.TechStack.Contains(technology) == true
            || (name is not null && w.Facet<GameFacet>() is { } game
                && (string.Equals(game.Engine, name, StringComparison.OrdinalIgnoreCase)
                    || game.Engine.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)))
            || (tools.Count > 0 && ((w.Facet<FilmFacet>()?.Tools.Any(tools.Contains) ?? false)
                                    || (w.Facet<DesignFacet>()?.Tools.Any(tools.Contains) ?? false)));

        // Those pieces, published ones first - evidence a reader can open - then newest first. A
        // skill cites at most five.
        var pieces = (await _work.ListAll(portfolio.Value.Id, publishedOnly: false, ct))
            .Where(w => w.State != PublicationState.Archived && Uses(w))
            .OrderBy(w => w.State == PublicationState.Published ? 0 : 1)
            .ThenByDescending(w => w.Period.Start)
            .ToList();
        var evidence = pieces.Take(SkillEmphasis.MaxEvidence).ToList();

        // The practices those pieces are filed under, the most common first.
        var disciplines = evidence.SelectMany(w => w.Disciplines)
            .GroupBy(d => d)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key.Value)
            .Take(SkillEmphasis.MaxDisciplines)
            .ToList();

        var jobs = portfolio.Value.Experience
            .Where(e => e.Technologies.Contains(technology))
            .Select(e => $"{e.Role} · {e.Company}")
            .ToList();

        // Two pieces or a job make it something the owner leads with. A level is offered only as
        // far as the pieces carry it: Advanced from three, Proficient from one - never Expert,
        // which is a claim only the owner makes.
        var published = pieces.Count(w => w.State == PublicationState.Published);
        var tier = pieces.Count >= 2 || jobs.Count > 0 ? SkillTier.Primary : SkillTier.Secondary;
        SkillLevel? level = published >= 3 ? SkillLevel.Advanced : pieces.Count >= 1 ? SkillLevel.Proficient : null;

        return Result<SkillSuggestionDto>.Ok(new SkillSuggestionDto(
            evidence.Select(w => w.Id.Value).ToList(),
            disciplines,
            tier.ToString(),
            level?.ToString(),
            pieces.Count,
            jobs));
    }
}
