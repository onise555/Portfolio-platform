using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;

namespace Folio.Application.Content;

// SPEC 19, read back. A translation could be written and deleted but never read by its owner:
// the admin showed what existed by asking the public site for `?lang=`, which answers only for
// published content and falls back to the original where there is none - so a draft's
// translation, or the difference between "not translated" and "translated the same", could not
// be seen at all. Pages and throughlines have their own reads beside their other owner reads.

/// <summary>The translations a piece has.</summary>
public sealed record ListWorkTranslationsQuery(Guid ActorId, Guid WorkItemId) : IQuery<IReadOnlyList<WorkTranslationDto>>;

/// <summary>The translations the profile has.</summary>
public sealed record ListProfileTranslationsQuery(Guid ActorId, Guid PortfolioId) : IQuery<IReadOnlyList<ProfileTranslationDto>>;

public sealed class ListWorkTranslationsHandler : IQueryHandler<ListWorkTranslationsQuery, IReadOnlyList<WorkTranslationDto>>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;

    public ListWorkTranslationsHandler(IWorkItemRepository work, IPortfolioRepository portfolios)
    {
        _work = work;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<WorkTranslationDto>>> Handle(ListWorkTranslationsQuery q, CancellationToken ct)
    {
        var item = await WorkItemAccess.ForReader(_work, _portfolios, q.WorkItemId, q.ActorId, ct);
        if (item.IsFailure) return Result<IReadOnlyList<WorkTranslationDto>>.Fail(item.Error);

        return Result<IReadOnlyList<WorkTranslationDto>>.Ok(item.Value.Translations
            .OrderBy(t => t.Language, StringComparer.Ordinal)
            .Select(t => new WorkTranslationDto(t.Language, t.Title, t.Summary,
                item.Value.BlockTranslations.FirstOrDefault(b => b.Language == t.Language)?.Blocks
                    .Select(BlockMapper.FromDomain).ToList()))
            .ToList());
    }
}

public sealed class ListProfileTranslationsHandler : IQueryHandler<ListProfileTranslationsQuery, IReadOnlyList<ProfileTranslationDto>>
{
    private readonly IPortfolioRepository _portfolios;

    public ListProfileTranslationsHandler(IPortfolioRepository portfolios) => _portfolios = portfolios;

    public async Task<Result<IReadOnlyList<ProfileTranslationDto>>> Handle(ListProfileTranslationsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<ProfileTranslationDto>>.Fail(portfolio.Error);

        return Result<IReadOnlyList<ProfileTranslationDto>>.Ok(portfolio.Value.ProfileTranslations
            .OrderBy(t => t.Language, StringComparer.Ordinal)
            .Select(t => new ProfileTranslationDto(t.Language, t.Headline, t.Bio, t.AvailabilityNote,
                new Dictionary<string, string>(t.SectionTitles, StringComparer.Ordinal),
                t.Faces.ToDictionary(kv => kv.Key, kv => new FaceTranslationDto(kv.Value.Headline, kv.Value.Bio), StringComparer.Ordinal),
                t.ResponseTime, t.Location))
            .ToList());
    }
}
