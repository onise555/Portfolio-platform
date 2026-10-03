using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Domain.Pages;

/// <summary>
/// Privacy, imprint, "uses", "now" - and anything else the owner needs a page for.
/// </summary>
public enum PageKind { Privacy, Imprint, Uses, Now, Custom }

/// <summary>
/// A standing page that is not a piece of work.
///
/// <para>The system had work items and hard-coded routes and nothing else, so a privacy policy
/// had nowhere to live - and specification 7.4 requires one for GDPR. That is not a nice-to-have:
/// a site that collects a testimonial with a name and an email address and has no privacy notice
/// is one that should not be collecting them.</para>
///
/// <para>It reuses the same eight content blocks a case study uses, because a policy is prose
/// with headings and occasionally a table, and a second content model would be a second renderer,
/// a second editor and a second set of bugs.</para>
/// </summary>
public sealed class Page : AggregateRoot<PageId>
{
#pragma warning disable CS8618 // EF Core materialization
    private Page() { }
#pragma warning restore CS8618

    public const int MaxTitle = 120;
    public const int MaxBlocks = 60;

    private readonly List<ContentBlock> _blocks = new();
    private readonly List<PageTranslation> _translations = new();

    private Page(PageId id, PortfolioId portfolioId, PageKind kind, Slug slug, string title) : base(id)
    {
        PortfolioId = portfolioId;
        Kind = kind;
        Slug = slug;
        Title = title;
        State = PublicationState.Draft;
        Seo = SeoMetadata.Empty;
    }

    public PortfolioId PortfolioId { get; private set; }
    public PageKind Kind { get; private set; }
    public Slug Slug { get; private set; }
    public string Title { get; private set; }
    public PublicationState State { get; private set; }
    public SeoMetadata Seo { get; private set; }

    /// <summary>Whether it appears in the footer, which is where a policy is looked for.</summary>
    public bool ShowInFooter { get; private set; }

    /// <summary>
    /// Whether it appears in the header, in the owner's order, beside Work and About. Off by
    /// default: a privacy notice belongs in the footer, and a header that lists every page is a
    /// header nobody reads. UI-PLAN §6.3.
    /// </summary>
    public bool ShowInHeader { get; private set; }

    public int Order { get; private set; }

    public IReadOnlyList<ContentBlock> Blocks => _blocks;

    public IReadOnlyList<PageTranslation> Translations => _translations;

    /// <summary>Upsert: translating again replaces the previous version rather than adding one.</summary>
    public Result SetTranslation(PageTranslation translation)
    {
        _translations.RemoveAll(t => string.Equals(t.Language, translation.Language, StringComparison.Ordinal));
        _translations.Add(translation);
        return Result.Ok();
    }

    public Result RemoveTranslation(string? language)
    {
        var code = Translation.Normalise(language);
        var removed = _translations.RemoveAll(t => string.Equals(t.Language, code, StringComparison.Ordinal));
        return removed == 0
            ? Result.Fail(new Error("translation.not_found", "There is no translation in that language."))
            : Result.Ok();
    }

    /// <summary>
    /// The title and blocks in a language, or the page's own when there is no translation.
    /// Language is null for the page's own text: a page does not know the portfolio's locale,
    /// and the caller that does fills it in.
    /// </summary>
    public (string Title, IReadOnlyList<ContentBlock> Blocks, string? Language) InLanguage(string? language)
    {
        var code = Translation.Normalise(language);
        var match = code.Length == 0 ? null
            : _translations.FirstOrDefault(t => string.Equals(t.Language, code, StringComparison.Ordinal));
        return match is null ? (Title, Blocks, null) : (match.Title, match.Blocks, match.Language);
    }

    public static Result<Page> Create(
        PortfolioId portfolioId, PageKind kind, Slug slug, string title,
        bool showInFooter = true, int order = 0, bool showInHeader = false)
    {
        var check = Validate(title, order);
        if (check.IsFailure) return Result<Page>.Fail(check.Error);

        var page = new Page(PageId.New(), portfolioId, kind, slug, title.Trim())
        {
            ShowInFooter = showInFooter,
            ShowInHeader = showInHeader,
            Order = order
        };

        return Result<Page>.Ok(page);
    }

    public Result Rename(string title, int order, bool showInFooter, bool showInHeader = false)
    {
        var check = Validate(title, order);
        if (check.IsFailure) return check;

        Title = title.Trim();
        Order = order;
        ShowInFooter = showInFooter;
        ShowInHeader = showInHeader;
        return Result.Ok();
    }

    public Result ChangeSlug(Slug slug)
    {
        Slug = slug;
        return Result.Ok();
    }

    public Result UpdateSeo(SeoMetadata seo)
    {
        Seo = seo;
        return Result.Ok();
    }

    public Result ReplaceBlocks(IReadOnlyList<ContentBlock> blocks)
    {
        if (blocks.Count > MaxBlocks)
            return Result.Fail(new Error("page.blocks_limit", $"At most {MaxBlocks} blocks."));
        if (blocks.Select(b => b.Id).Distinct().Count() != blocks.Count)
            return Result.Fail(new Error("page.blocks_invalid", "Block ids must be unique."));

        var orders = blocks.Select(b => b.Order).OrderBy(o => o).ToList();
        for (var i = 0; i < orders.Count; i++)
        {
            if (orders[i] != i)
                return Result.Fail(new Error("page.blocks_invalid",
                    "Block orders must be contiguous starting at 0."));
        }

        var ordered = blocks.OrderBy(b => b.Order).ToList();
        _blocks.Clear();
        _blocks.AddRange(ordered);
        return Result.Ok();
    }

    public Result Publish()
    {
        if (State == PublicationState.Published)
            return Result.Fail(new Error("page.already_published", "This page is already published."));

        // An empty policy page is worse than none: it looks like the obligation was met.
        if (_blocks.Count == 0)
            return Result.Fail(new Error("page.blocks_required", "A page needs content to publish."));

        State = PublicationState.Published;
        return Result.Ok();
    }

    public Result Unpublish()
    {
        if (State != PublicationState.Published)
            return Result.Fail(new Error("page.not_published", "Only a published page can be unpublished."));

        State = PublicationState.Draft;
        return Result.Ok();
    }

    private static Result Validate(string title, int order)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > MaxTitle)
            return Result.Fail(new Error("page.title", $"A title is required (max {MaxTitle} chars)."));
        if (order < 0)
            return Result.Fail(new Error("page.order", "Order cannot be negative."));
        return Result.Ok();
    }

    /// <summary>
    /// Every media asset the page's blocks and og:image refer to. See
    /// <see cref="Work.WorkItem.MediaReferences"/> for why.
    /// </summary>
    public IReadOnlySet<MediaId> MediaReferences()
    {
        var ids = new HashSet<MediaId>();
        if (Seo.OgImage is { } og) ids.Add(og);
        foreach (var block in _blocks)
        {
            switch (block)
            {
                case Work.MediaBlock m: ids.Add(m.Media); break;
                case Work.ComparisonBlock c: ids.Add(c.Before); ids.Add(c.After); break;
            }
        }
        return ids;
    }
}
