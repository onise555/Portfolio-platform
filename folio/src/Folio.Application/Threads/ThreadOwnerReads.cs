using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;
using Thread = Folio.Domain.Threads.Thread;

namespace Folio.Application.Threads;

// The owner's reads of their throughlines. The public reads answer only for a published
// portfolio and show evidence only where it points at published work; the owner needs both
// before anything is published, and a draft piece of evidence as a card rather than a bare id.

/// <summary>Every throughline of the portfolio, in the owner's order, evidence as cards.</summary>
public sealed record ListOwnerThreadsQuery(Guid ActorId, Guid PortfolioId) : IQuery<IReadOnlyList<ThreadDto>>;

/// <summary>One throughline, evidence as cards, drafts included.</summary>
public sealed record ReadThreadQuery(Guid ActorId, Guid ThreadId) : IQuery<ThreadDto>;

/// <summary>The translations the throughline has.</summary>
public sealed record ListThreadTranslationsQuery(Guid ActorId, Guid ThreadId) : IQuery<IReadOnlyList<ThreadTranslationDto>>;

public sealed class ListOwnerThreadsHandler : IQueryHandler<ListOwnerThreadsQuery, IReadOnlyList<ThreadDto>>
{
    private readonly IThreadRepository _threads;
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IMediaAssetRepository _media;

    public ListOwnerThreadsHandler(
        IThreadRepository threads, IPortfolioRepository portfolios, IWorkItemRepository work, IMediaAssetRepository media)
    {
        _threads = threads;
        _portfolios = portfolios;
        _work = work;
        _media = media;
    }

    public async Task<Result<IReadOnlyList<ThreadDto>>> Handle(ListOwnerThreadsQuery q, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, q.PortfolioId, q.ActorId, ct);
        if (portfolio.IsFailure) return Result<IReadOnlyList<ThreadDto>>.Fail(portfolio.Error);

        var threads = await _threads.ListByPortfolio(portfolio.Value.Id, ct);
        var cards = await EvidenceCards.For(_work, _media, portfolio.Value.Id, threads, ct);

        return Result<IReadOnlyList<ThreadDto>>.Ok(threads
            .OrderBy(t => t.Order)
            .Select(t => EvidenceCards.Attach(ThreadMapper.FromDomain(t, null, portfolio.Value.DefaultLocale), cards))
            .ToList());
    }
}

public sealed class ReadThreadHandler : IQueryHandler<ReadThreadQuery, ThreadDto>
{
    private readonly IThreadRepository _threads;
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IMediaAssetRepository _media;

    public ReadThreadHandler(
        IThreadRepository threads, IPortfolioRepository portfolios, IWorkItemRepository work, IMediaAssetRepository media)
    {
        _threads = threads;
        _portfolios = portfolios;
        _work = work;
        _media = media;
    }

    public async Task<Result<ThreadDto>> Handle(ReadThreadQuery q, CancellationToken ct)
    {
        var thread = await ThreadAccess.ForOwner(_threads, _portfolios, q.ThreadId, q.ActorId, ct);
        if (thread.IsFailure) return Result<ThreadDto>.Fail(thread.Error);

        var portfolio = await _portfolios.GetById(thread.Value.PortfolioId, ct);
        var cards = await EvidenceCards.For(_work, _media, thread.Value.PortfolioId, [thread.Value], ct);
        return Result<ThreadDto>.Ok(EvidenceCards.Attach(ThreadMapper.FromDomain(thread.Value, null, portfolio?.DefaultLocale), cards));
    }
}

public sealed class ListThreadTranslationsHandler : IQueryHandler<ListThreadTranslationsQuery, IReadOnlyList<ThreadTranslationDto>>
{
    private readonly IThreadRepository _threads;
    private readonly IPortfolioRepository _portfolios;

    public ListThreadTranslationsHandler(IThreadRepository threads, IPortfolioRepository portfolios)
    {
        _threads = threads;
        _portfolios = portfolios;
    }

    public async Task<Result<IReadOnlyList<ThreadTranslationDto>>> Handle(ListThreadTranslationsQuery q, CancellationToken ct)
    {
        var thread = await ThreadAccess.ForOwner(_threads, _portfolios, q.ThreadId, q.ActorId, ct);
        if (thread.IsFailure) return Result<IReadOnlyList<ThreadTranslationDto>>.Fail(thread.Error);

        return Result<IReadOnlyList<ThreadTranslationDto>>.Ok(thread.Value.Translations
            .OrderBy(t => t.Language, StringComparer.Ordinal)
            .Select(t => new ThreadTranslationDto(t.Language, t.Title, t.Claim))
            .ToList());
    }
}

/// <summary>The work a set of throughlines cites, as cards, drafts included - the owner's view.</summary>
internal static class EvidenceCards
{
    public static async Task<IReadOnlyDictionary<Guid, WorkItemSummaryDto>> For(
        IWorkItemRepository work, IMediaAssetRepository media, PortfolioId portfolioId,
        IReadOnlyList<Thread> threads, CancellationToken ct)
    {
        var wanted = threads.SelectMany(t => t.Evidence).Select(e => e.Work).ToHashSet();
        if (wanted.Count == 0) return new Dictionary<Guid, WorkItemSummaryDto>();

        var cited = (await work.ListAll(portfolioId, publishedOnly: false, ct))
            .Where(w => wanted.Contains(w.Id))
            .ToList();
        var covers = (await MediaRefs.Resolve(media,
                cited.Where(w => w.CoverImage is not null).Select(w => w.CoverImage!.Value).ToHashSet(), ct))
            .ToDictionary(r => r.Id);

        return cited.ToDictionary(
            w => w.Id.Value,
            w => WorkItemProjection.ToSummary(w,
                w.CoverImage is { } c && covers.TryGetValue(c.Value, out var cover)
                    ? new CoverImageDto(cover.Id, cover.Url["/media/".Length..], cover.AltText, cover.Width, cover.Height, cover.Placeholder)
                    : null));
    }

    public static ThreadDto Attach(ThreadDto dto, IReadOnlyDictionary<Guid, WorkItemSummaryDto> cards) => dto with
    {
        Evidence = dto.Evidence.Select(e => e with { Work = cards.GetValueOrDefault(e.WorkItemId) }).ToList(),
    };
}
