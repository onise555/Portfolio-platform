using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Thread = Folio.Domain.Threads.Thread;
using ThreadEvidence = Folio.Domain.Threads.ThreadEvidence;
using ThreadTranslation = Folio.Domain.Threads.ThreadTranslation;

namespace Folio.Application.Threads;

// A throughline is a claim about the person, not about a project, so it belongs to the portfolio
// and is written by its owner. Everything here goes through PortfolioAccess for that reason: the
// invariant that a thread spans two disciplines is the domain's, and who may assert it is ours.

public sealed record CreateThreadCommand(
    Guid ActorId, Guid PortfolioId, string Slug, string Title, string Claim, int Order,
    IReadOnlyList<ThreadEvidenceDto> Evidence) : ICommand<Guid>;

public sealed record UpdateThreadCommand(
    Guid ActorId, Guid ThreadId, string Slug, string Title, string Claim, int Order,
    IReadOnlyList<ThreadEvidenceDto> Evidence) : ICommand<bool>;

public sealed record DeleteThreadCommand(Guid ActorId, Guid ThreadId) : ICommand<bool>;

public sealed record ListThreadsQuery(string PortfolioSlug, string? Language = null) : IQuery<IReadOnlyList<ThreadDto>>;

/// <summary>SPEC 19: a throughline's title and claim in another language. Upsert.</summary>
public sealed record SetThreadTranslationCommand(
    Guid ActorId, Guid ThreadId, string Language, string Title, string Claim) : ICommand<bool>;

public sealed record RemoveThreadTranslationCommand(Guid ActorId, Guid ThreadId, string Language) : ICommand<bool>;

public sealed class SetThreadTranslationHandler : ICommandHandler<SetThreadTranslationCommand, bool>
{
    private readonly IThreadRepository _threads;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public SetThreadTranslationHandler(IThreadRepository threads, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _threads = threads;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SetThreadTranslationCommand c, CancellationToken ct)
    {
        var thread = await ThreadAccess.ForOwner(_threads, _portfolios, c.ThreadId, c.ActorId, ct);
        if (thread.IsFailure) return Result<bool>.Fail(thread.Error);

        var portfolio = await _portfolios.GetById(thread.Value.PortfolioId, ct);
        if (portfolio is not null && Domain.Work.Translation.Normalise(c.Language) == portfolio.DefaultLocale)
            return Result<bool>.Fail(new Error("translation.primary",
                $"{portfolio.DefaultLocale} is this portfolio's own language and the throughline is written in it."));

        var translation = ThreadTranslation.Create(c.Language, c.Title, c.Claim);
        if (translation.IsFailure) return Result<bool>.Fail(translation.Error);

        var set = thread.Value.SetTranslation(translation.Value);
        if (set.IsFailure) return Result<bool>.Fail(set.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class RemoveThreadTranslationHandler : ICommandHandler<RemoveThreadTranslationCommand, bool>
{
    private readonly IThreadRepository _threads;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public RemoveThreadTranslationHandler(IThreadRepository threads, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _threads = threads;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(RemoveThreadTranslationCommand c, CancellationToken ct)
    {
        var thread = await ThreadAccess.ForOwner(_threads, _portfolios, c.ThreadId, c.ActorId, ct);
        if (thread.IsFailure) return Result<bool>.Fail(thread.Error);

        var removed = thread.Value.RemoveTranslation(c.Language);
        if (removed.IsFailure) return Result<bool>.Fail(removed.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class CreateThreadHandler : ICommandHandler<CreateThreadCommand, Guid>
{
    private readonly IThreadRepository _threads;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public CreateThreadHandler(IThreadRepository threads, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _threads = threads;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(CreateThreadCommand c, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, c.PortfolioId, c.ActorId, ct);
        if (portfolio.IsFailure) return Result<Guid>.Fail(portfolio.Error);

        var evidence = ThreadMapper.ToDomain(c.Evidence);
        if (evidence.IsFailure) return Result<Guid>.Fail(evidence.Error);

        var slug = Slug.Create(c.Slug);
        if (slug.IsFailure) return Result<Guid>.Fail(slug.Error);

        if (await _threads.SlugExists(portfolio.Value.Id, slug.Value.Value, null, ct))
            return Result<Guid>.Fail(ApplicationErrors.ThreadSlugTaken);

        var thread = Thread.Create(portfolio.Value.Id, slug.Value, c.Title, c.Claim, c.Order, evidence.Value);
        if (thread.IsFailure) return Result<Guid>.Fail(thread.Error);

        _threads.Add(thread.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(thread.Value.Id.Value);
    }
}

public sealed class UpdateThreadHandler : ICommandHandler<UpdateThreadCommand, bool>
{
    private readonly IThreadRepository _threads;
    private readonly IPortfolioRepository _portfolios;
    private readonly IRedirectRepository _redirects;
    private readonly IUnitOfWork _uow;
    private readonly IDateTimeProvider _clock;

    public UpdateThreadHandler(
        IThreadRepository threads, IPortfolioRepository portfolios, IRedirectRepository redirects,
        IUnitOfWork uow, IDateTimeProvider clock)
    {
        _threads = threads;
        _portfolios = portfolios;
        _redirects = redirects;
        _uow = uow;
        _clock = clock;
    }

    public async Task<Result<bool>> Handle(UpdateThreadCommand c, CancellationToken ct)
    {
        var loaded = await ThreadAccess.ForOwner(_threads, _portfolios, c.ThreadId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        var evidence = ThreadMapper.ToDomain(c.Evidence);
        if (evidence.IsFailure) return Result<bool>.Fail(evidence.Error);

        var thread = loaded.Value;

        var slug = Slug.Create(c.Slug);
        if (slug.IsFailure) return Result<bool>.Fail(slug.Error);

        // Excluding itself, or saving a thread without changing its address would collide with
        // the row being saved.
        if (await _threads.SlugExists(thread.PortfolioId, slug.Value.Value, thread.Id, ct))
            return Result<bool>.Fail(ApplicationErrors.ThreadSlugTaken);

        // Evidence first. If the new set fails the two-discipline rule the whole edit is refused,
        // and refusing before the rename means a rejected save leaves nothing half-applied.
        var replaced = thread.ReplaceEvidence(evidence.Value);
        if (replaced.IsFailure) return Result<bool>.Fail(replaced.Error);

        var renamed = thread.Rename(c.Title, c.Claim);
        if (renamed.IsFailure) return Result<bool>.Fail(renamed.Error);

        // The old address answers with the new one: a throughline is in the sitemap now, so its
        // address is held by search engines as well as by whoever it was sent to.
        var previous = thread.Slug.Value;
        var readdressed = thread.ChangeSlug(slug.Value);
        if (readdressed.IsFailure) return Result<bool>.Fail(readdressed.Error);

        var reordered = thread.Reorder(c.Order);
        if (reordered.IsFailure) return Result<bool>.Fail(reordered.Error);

        // Last, once nothing else can refuse the edit, so a refused save writes no redirect.
        var kept = await AddressMoves.Record(_redirects, thread.PortfolioId,
            PublicPaths.Thread(previous), PublicPaths.Thread(slug.Value.Value), _clock, ct);
        if (kept.IsFailure) return Result<bool>.Fail(kept.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class DeleteThreadHandler : ICommandHandler<DeleteThreadCommand, bool>
{
    private readonly IThreadRepository _threads;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public DeleteThreadHandler(IThreadRepository threads, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _threads = threads;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(DeleteThreadCommand c, CancellationToken ct)
    {
        var loaded = await ThreadAccess.ForOwner(_threads, _portfolios, c.ThreadId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<bool>.Fail(loaded.Error);

        // Nothing references a thread, so nothing has to be checked before removing it. A thread
        // points outwards at work and disciplines; the arrows do not come back.
        _threads.Remove(loaded.Value);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

/// <summary>Public: the throughline page is the argument, so it is readable without an account.</summary>
public sealed class ListThreadsHandler : IQueryHandler<ListThreadsQuery, IReadOnlyList<ThreadDto>>
{
    private readonly IThreadRepository _threads;
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IMediaAssetRepository _media;
    private readonly ITechnologyRepository _technologies;

    public ListThreadsHandler(
        IThreadRepository threads, IPortfolioRepository portfolios,
        IWorkItemRepository work, IMediaAssetRepository media, ITechnologyRepository technologies)
    {
        _threads = threads;
        _portfolios = portfolios;
        _work = work;
        _media = media;
        _technologies = technologies;
    }

    public async Task<Result<IReadOnlyList<ThreadDto>>> Handle(ListThreadsQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != Domain.Work.PublicationState.Published)
            return Result<IReadOnlyList<ThreadDto>>.Fail(ApplicationErrors.PortfolioNotFound);

        var threads = await _threads.ListByPortfolio(portfolio.Id, ct);

        // The evidence carries its piece here as it does on one throughline's page: the index
        // lists each claim with the pieces that prove it, and it used to receive ids alone - so a
        // reader's index judged every throughline unfollowable and said none were written.
        var dtos = threads.Select(t => ThreadMapper.FromDomain(t, q.Language, portfolio.DefaultLocale)).ToList();
        var cards = await ThreadCards.For(_work, _media, _technologies, portfolio.Id,
            threads.SelectMany(t => t.Evidence).Select(e => e.Work), q.Language, ct);

        return Result<IReadOnlyList<ThreadDto>>.Ok(dtos.Select(d => ThreadCards.Attach(d, cards)).ToList());
    }
}

/// <summary>
/// The published pieces a throughline's evidence names, as the cards the page draws - the same
/// cards the work index draws, in the reader's language - whether for one throughline or the
/// whole list. A piece that is not published is left out - to a visitor it is an id and a note,
/// never a card.
/// </summary>
internal static class ThreadCards
{
    public static async Task<IReadOnlyDictionary<Guid, WorkItemSummaryDto>> For(
        IWorkItemRepository work, IMediaAssetRepository media, ITechnologyRepository technologies,
        PortfolioId portfolio, IEnumerable<WorkItemId> named, string? language, CancellationToken ct)
    {
        var wanted = named.ToHashSet();
        if (wanted.Count == 0) return new Dictionary<Guid, WorkItemSummaryDto>();

        var published = (await work.ListAll(portfolio, publishedOnly: true, ct))
            .Where(w => wanted.Contains(w.Id))
            .ToList();
        var card = await WorkCards.For(published, media, technologies, language, ct);

        return published.ToDictionary(w => w.Id.Value, card);
    }

    public static ThreadDto Attach(ThreadDto dto, IReadOnlyDictionary<Guid, WorkItemSummaryDto> cards) => dto with
    {
        Evidence = dto.Evidence
            .Select(e => e with { Work = cards.GetValueOrDefault(e.WorkItemId) })
            .ToList(),
    };
}

/// <summary>
/// One throughline, by name.
///
/// <para>ARCHITECTURE 19's T10 is a page about a single thread - the pipeline argument holding
/// across three disciplines - and until this existed the only way to reach one publicly was to
/// fetch every thread the portfolio has and pick. That works and is what the front end would have
/// done; it also means the one thing here most worth sending to somebody had no address to send.</para>
/// </summary>
public sealed record GetThreadQuery(string PortfolioSlug, string ThreadSlug, string? Language = null) : IQuery<ThreadDto>;

public sealed class GetThreadHandler : IQueryHandler<GetThreadQuery, ThreadDto>
{
    private readonly IThreadRepository _threads;
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IMediaAssetRepository _media;
    private readonly ITechnologyRepository _technologies;

    public GetThreadHandler(
        IThreadRepository threads, IPortfolioRepository portfolios,
        IWorkItemRepository work, IMediaAssetRepository media, ITechnologyRepository technologies)
    {
        _threads = threads;
        _portfolios = portfolios;
        _work = work;
        _media = media;
        _technologies = technologies;
    }

    public async Task<Result<ThreadDto>> Handle(GetThreadQuery q, CancellationToken ct)
    {
        // A draft portfolio answers not-found rather than forbidden, the same as every other
        // public read here: whether an unpublished portfolio exists is not a visitor's business.
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != Domain.Work.PublicationState.Published)
            return Result<ThreadDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var thread = await _threads.GetBySlug(portfolio.Id, q.ThreadSlug, ct);
        if (thread is null) return Result<ThreadDto>.Fail(ApplicationErrors.ThreadNotFound);

        // The evidence as cards. Published work only: a piece of evidence pointing at a draft
        // is an id and a note to a visitor, never a card, so the draft stays invisible.
        var cards = await ThreadCards.For(_work, _media, _technologies, portfolio.Id, thread.Evidence.Select(e => e.Work), q.Language, ct);
        return Result<ThreadDto>.Ok(ThreadCards.Attach(
            ThreadMapper.FromDomain(thread, q.Language, portfolio.DefaultLocale), cards));
    }
}

internal static class ThreadAccess
{
    public static async Task<Result<Thread>> ForOwner(
        IThreadRepository threads, IPortfolioRepository portfolios,
        Guid threadId, Guid actorId, CancellationToken ct)
    {
        var thread = await threads.GetById(new ThreadId(threadId), ct);
        if (thread is null) return Result<Thread>.Fail(ApplicationErrors.ThreadNotFound);

        var portfolio = await portfolios.GetById(thread.PortfolioId, ct);
        if (portfolio is null) return Result<Thread>.Fail(ApplicationErrors.PortfolioNotFound);
        if (portfolio.OwnerId.Value != actorId) return Result<Thread>.Fail(ApplicationErrors.PortfolioForbidden);

        return Result<Thread>.Ok(thread);
    }
}

public static class ThreadMapper
{
    public static ThreadDto FromDomain(Thread t, string? language = null, string? defaultLocale = null)
    {
        var text = t.InLanguage(language);
        return new(t.Id.Value, t.Slug.Value, text.Title, text.Claim, t.Order,
            t.Evidence
                .Select(e => new ThreadEvidenceDto(e.Work.Value, e.Discipline.Value, e.Note, e.Anchor?.Value))
                .ToList(),
            text.Language ?? defaultLocale,
            t.Translations.Select(x => x.Language).OrderBy(l => l, StringComparer.Ordinal).ToList());
    }

    public static Result<List<ThreadEvidence>> ToDomain(IReadOnlyList<ThreadEvidenceDto> dtos)
    {
        var evidence = new List<ThreadEvidence>();

        foreach (var dto in dtos)
        {
            var built = ThreadEvidence.Create(
                new WorkItemId(dto.WorkItemId), new DisciplineId(dto.DisciplineId), dto.Note,
                dto.AnchorBlockId is null ? null : new BlockId(dto.AnchorBlockId.Value));

            if (built.IsFailure) return Result<List<ThreadEvidence>>.Fail(built.Error);
            evidence.Add(built.Value);
        }

        return Result<List<ThreadEvidence>>.Ok(evidence);
    }
}
