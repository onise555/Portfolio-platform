using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Work;

// Two ways a piece is written again: in another language, block by block, and as a new draft
// started from an existing piece.

public sealed record SetWorkItemBlockTranslationCommand(
    Guid ActorId, Guid WorkItemId, string Language, IReadOnlyList<BlockDto> Blocks) : ICommand<bool>;

public sealed record RemoveWorkItemBlockTranslationCommand(Guid ActorId, Guid WorkItemId, string Language)
    : ICommand<bool>;

/// <summary>
/// The case study in another language, mirroring how a page is translated: the whole block list
/// for one language, replaced on every save. The blocks are mapped exactly as the piece's own are,
/// so a translated block obeys every rule the original does.
/// </summary>
public sealed class SetWorkItemBlockTranslationHandler : ICommandHandler<SetWorkItemBlockTranslationCommand, bool>
{
    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public SetWorkItemBlockTranslationHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<bool>> Handle(SetWorkItemBlockTranslationCommand c, CancellationToken ct)
    {
        var item = await WorkItemAccess.ForDraftEditor(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (item.IsFailure) return Result<bool>.Fail(item.Error);

        // A translated block that shares an id with the original keeps the original's design when
        // it sends none of its own, the way a re-sent block list does: translating the words is
        // not a request to restyle the page.
        var styles = item.Value.Blocks.ToDictionary(b => b.Id.Value, b => b.Style);
        var blocks = new List<ContentBlock>((c.Blocks ?? Array.Empty<BlockDto>()).Count);

        for (var i = 0; i < (c.Blocks?.Count ?? 0); i++)
        {
            var entry = c.Blocks![i];
            var existing = entry?.Id is { } known && styles.TryGetValue(known, out var kept) ? kept : null;

            var mapped = BlockMapper.ToDomain(i, entry, existing);
            if (mapped.IsFailure) return Result<bool>.Fail(mapped.Error);
            blocks.Add(mapped.Value);
        }

        var translation = BlockTranslation.Create(c.Language, blocks);
        if (translation.IsFailure) return Result<bool>.Fail(translation.Error);

        var set = item.Value.SetBlockTranslation(translation.Value);
        if (set.IsFailure) return Result<bool>.Fail(set.Error);

        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }
}

public sealed class RemoveWorkItemBlockTranslationHandler : WorkItemCommandHandler<RemoveWorkItemBlockTranslationCommand>
{
    /// <summary>A collaborator may, on a draft (docs/ROLES.md).</summary>
    protected override bool CollaboratorsMay => true;

    public RemoveWorkItemBlockTranslationHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
        : base(work, portfolios, uow) { }

    protected override Guid ActorOf(RemoveWorkItemBlockTranslationCommand c) => c.ActorId;
    protected override Guid WorkItemOf(RemoveWorkItemBlockTranslationCommand c) => c.WorkItemId;

    protected override Result Apply(WorkItem item, RemoveWorkItemBlockTranslationCommand c) =>
        item.RemoveBlockTranslation(c.Language);
}

/// <summary>
/// A new draft started from an existing piece: its blocks, facets, tags, practices, layout and
/// cover, under the slug "{slug}-copy" (then -copy-2, -copy-3 while those are taken), titled
/// "{title} (copy)" where that fits. Never published, whatever the original was.
///
/// <para>Left behind on purpose: the SEO record, so a copy never competes with its original for a
/// search result under the same words; awards, which the original won and the copy did not;
/// translations, which describe the original's words; the revision history; and the schedule.
/// Block ids are new, so a throughline anchored to the original's blocks stays anchored there.</para>
/// </summary>
public sealed record DuplicateWorkItemCommand(Guid ActorId, Guid WorkItemId) : ICommand<Guid>;

public sealed class DuplicateWorkItemHandler : ICommandHandler<DuplicateWorkItemCommand, Guid>
{
    private const int MaxAttempts = 50;

    private readonly IWorkItemRepository _work;
    private readonly IPortfolioRepository _portfolios;
    private readonly IUnitOfWork _uow;

    public DuplicateWorkItemHandler(IWorkItemRepository work, IPortfolioRepository portfolios, IUnitOfWork uow)
    {
        _work = work;
        _portfolios = portfolios;
        _uow = uow;
    }

    public async Task<Result<Guid>> Handle(DuplicateWorkItemCommand c, CancellationToken ct)
    {
        var loaded = await WorkItemAccess.ForReader(_work, _portfolios, c.WorkItemId, c.ActorId, ct);
        if (loaded.IsFailure) return Result<Guid>.Fail(loaded.Error);
        var source = loaded.Value;

        var slug = await FreeSlug(source, ct);
        if (slug is null)
            return Result<Guid>.Fail(new Error("work.copy_slug_taken",
                "Every copy address for this piece is taken; rename one of the copies and try again."));

        var title = $"{source.Title} (copy)";
        if (title.Length > Translation.MaxTitleLength) title = source.Title;

        var created = WorkItem.Create(source.PortfolioId, title, source.Summary, slug, source.Period,
            source.Disciplines, source.PrimaryLanguage);
        if (created.IsFailure) return Result<Guid>.Fail(created.Error);
        var copy = created.Value;

        // Fresh block ids, same order and content: a copy's blocks are its own from now on.
        var blocks = source.Blocks.Select(b => b with { Id = BlockId.New() }).ToList();
        foreach (var step in new Func<Result>[]
        {
            () => copy.ReplaceBlocks(blocks),
            () => copy.ReplaceFacets(source.Facets),
            () => copy.ReplaceTags(source.Tags),
            () => copy.SetCustomLayout(source.CustomLayout),
        })
        {
            var applied = step();
            if (applied.IsFailure) return Result<Guid>.Fail(applied.Error);
        }

        if (source.CoverImage is { } cover) copy.SetCover(cover);

        _work.Add(copy);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Ok(copy.Id.Value);
    }

    private async Task<Slug?> FreeSlug(WorkItem source, CancellationToken ct)
    {
        // Shortened so the suffix always fits; a slug at the length limit would otherwise have no
        // room for "-copy" and every copy would fail validation.
        var stem = source.Slug.Value.Length > Slug.MaxLength - 10
            ? source.Slug.Value[..(Slug.MaxLength - 10)].TrimEnd('-')
            : source.Slug.Value;

        for (var n = 1; n <= MaxAttempts; n++)
        {
            var candidate = n == 1 ? $"{stem}-copy" : string.Create(
                System.Globalization.CultureInfo.InvariantCulture, $"{stem}-copy-{n}");

            var parsed = Slug.Create(candidate);
            if (parsed.IsFailure) return null;
            if (!await _work.SlugExists(source.PortfolioId, parsed.Value.Value, ct)) return parsed.Value;
        }

        return null;
    }
}
