using System.Text.RegularExpressions;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Taxonomy;

namespace Folio.Application.Work;

/// <summary>
/// SPEC §3.5: a repository address in, a draft of the piece out. The host's description or the
/// README's first paragraph is the summary, its languages are the stack, its README the body,
/// its homepage the live link. A draft, corrected by the owner and created by the next command.
/// </summary>
public sealed record DraftFromRepositoryCommand(Guid ActorId, Guid PortfolioId, string RepositoryUrl) : ICommand<RepositoryDraftDto>;

public sealed class DraftFromRepositoryHandler : ICommandHandler<DraftFromRepositoryCommand, RepositoryDraftDto>
{
    public const int MaxSummary = 500;
    public const int MaxBody = 20_000;
    public const int MaxTechnologies = 12;

    private readonly IPortfolioRepository _portfolios;
    private readonly IRepositoryReader _reader;
    private readonly IDateTimeProvider _clock;

    public DraftFromRepositoryHandler(IPortfolioRepository portfolios, IRepositoryReader reader, IDateTimeProvider clock)
    {
        _portfolios = portfolios;
        _reader = reader;
        _clock = clock;
    }

    public async Task<Result<RepositoryDraftDto>> Handle(DraftFromRepositoryCommand command, CancellationToken ct)
    {
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, command.PortfolioId, command.ActorId, ct);
        if (portfolio.IsFailure) return Result<RepositoryDraftDto>.Fail(portfolio.Error);

        var url = WebUrl.Create(command.RepositoryUrl);
        if (url.IsFailure) return Result<RepositoryDraftDto>.Fail(url.Error);

        if (!_reader.Supports(url.Value))
            return Result<RepositoryDraftDto>.Fail(new Error("repository.unsupported_host",
                "Only GitHub repositories can be read into a draft; for another host, create the piece and paste the link."));

        var repo = await _reader.Read(url.Value, ct);
        if (repo is null)
            return Result<RepositoryDraftDto>.Fail(new Error("repository.unreachable",
                "The repository could not be read: it may be private, missing, or the host did not answer."));

        return Result<RepositoryDraftDto>.Ok(Draft(repo, url.Value, _clock.UtcNow));
    }

    public static RepositoryDraftDto Draft(RepositorySnapshot repo, WebUrl url, DateTimeOffset now)
    {
        var warnings = new List<string>();

        var title = Humanise(repo.Name);
        var slug = Regex.Replace(repo.Name.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        if (slug.Length < Slug.MinLength) slug = (slug + "-repo").Trim('-');

        var summary = Cap(FirstParagraph(repo.Description) ?? FirstParagraph(repo.Readme) ?? string.Empty, MaxSummary);
        if (summary.Length == 0)
        {
            summary = $"{title}, read from its repository.";
            warnings.Add("The repository has no description and no README paragraph to summarise from; the summary is a placeholder.");
        }

        var technologies = repo.Languages
            .OrderByDescending(l => l.Value)
            .Select(l => l.Key)
            .Where(name => name.Length is > 0 and <= 60)
            .Take(MaxTechnologies)
            .ToList();
        if (technologies.Count == 0) warnings.Add("The host reports no languages; add the stack by hand.");

        var body = repo.Readme is { Length: > 0 } ? Cap(repo.Readme.Trim(), MaxBody) : null;
        if (body is null) warnings.Add("The repository has no README, so the piece starts with no body.");

        var start = repo.PushedAt is { } pushed && pushed < now ? DateOnly.FromDateTime(pushed.UtcDateTime) : DateOnly.FromDateTime(now.UtcDateTime);
        warnings.Add("The start date is a guess; the host says when the repository was last pushed to, not when the work began.");

        return new RepositoryDraftDto(title, slug, summary, start, url.Value, repo.Homepage,
            technologies, body, repo.Stars, repo.Forks, repo.PushedAt, warnings);
    }

    /// <summary>"subtitle-translator" is "Subtitle Translator"; "folio_api" is "Folio Api".</summary>
    public static string Humanise(string name)
    {
        var words = Regex.Split(name, @"[-_.\s]+").Where(w => w.Length > 0)
            .Select(w => char.ToUpperInvariant(w[0]) + w[1..]);
        return string.Join(' ', words);
    }

    /// <summary>The first paragraph of prose: not a heading, not a badge line, not an image.</summary>
    public static string? FirstParagraph(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return null;

        var paragraphs = markdown.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Where(p => p.Length > 0);

        foreach (var paragraph in paragraphs)
        {
            if (paragraph.StartsWith('#') || paragraph.StartsWith("![", StringComparison.Ordinal)
                || paragraph.StartsWith("[![", StringComparison.Ordinal) || paragraph.StartsWith("<", StringComparison.Ordinal)
                || paragraph.StartsWith("```", StringComparison.Ordinal) || paragraph.StartsWith("- ", StringComparison.Ordinal)
                || paragraph.StartsWith("* ", StringComparison.Ordinal) || paragraph.StartsWith("|", StringComparison.Ordinal))
                continue;

            var plain = Regex.Replace(paragraph, @"!\[[^\]]*\]\([^)]*\)", string.Empty);
            plain = Regex.Replace(plain, @"\[([^\]]+)\]\([^)]*\)", "$1");
            plain = Regex.Replace(plain, @"[*_`]", string.Empty);
            plain = Regex.Replace(plain, @"\s+", " ").Trim();
            if (plain.Length >= 20) return plain;
        }

        return null;
    }

    private static string Cap(string text, int max) => text.Length <= max ? text : text[..max];
}

/// <summary>
/// The owner's yes: the piece is created through the commands that already own creation, the
/// facet and the blocks, so a draft that breaks a rule is refused with that rule's code and a
/// slug already in use is the ordinary refusal. Technology names resolve against the taxonomy by
/// name; the rest are created under Other for the owner to re-file.
/// </summary>
public sealed record ConfirmRepositoryDraftCommand(
    Guid ActorId, Guid PortfolioId, RepositoryDraftDto Draft, IReadOnlyList<Guid> DisciplineIds)
    : ICommand<RepositoryImportResultDto>;

public sealed class ConfirmRepositoryDraftHandler : ICommandHandler<ConfirmRepositoryDraftCommand, RepositoryImportResultDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly ITechnologyRepository _technologies;
    private readonly ICommandHandler<CreateWorkItemCommand, Guid> _create;
    private readonly ICommandHandler<SetWorkItemFacetCommand, bool> _facet;
    private readonly ICommandHandler<ReplaceWorkItemBlocksCommand, int> _blocks;
    private readonly IUnitOfWork _uow;

    public ConfirmRepositoryDraftHandler(
        IPortfolioRepository portfolios, ITechnologyRepository technologies,
        ICommandHandler<CreateWorkItemCommand, Guid> create,
        ICommandHandler<SetWorkItemFacetCommand, bool> facet,
        ICommandHandler<ReplaceWorkItemBlocksCommand, int> blocks,
        IUnitOfWork uow)
    {
        _portfolios = portfolios;
        _technologies = technologies;
        _create = create;
        _facet = facet;
        _blocks = blocks;
        _uow = uow;
    }

    public async Task<Result<RepositoryImportResultDto>> Handle(ConfirmRepositoryDraftCommand command, CancellationToken ct)
    {
        var draft = command.Draft;
        if (draft is null)
            return Result<RepositoryImportResultDto>.Fail(new Error("repository.draft_required", "Confirm needs the draft to create."));

        // Ownership before anything is written: the technologies below are shared taxonomy, and
        // a stranger must not be able to add to it by confirming a draft into somebody's portfolio.
        var portfolio = await PortfolioAccess.ForOwner(_portfolios, command.PortfolioId, command.ActorId, ct);
        if (portfolio.IsFailure) return Result<RepositoryImportResultDto>.Fail(portfolio.Error);

        var repository = WebUrl.Create(draft.RepositoryUrl);
        if (repository.IsFailure) return Result<RepositoryImportResultDto>.Fail(repository.Error);

        // Technologies first, so a name the taxonomy refuses stops everything before a piece exists.
        var known = (await _technologies.List(ct)).ToList();
        var ids = new List<Guid>();
        var created = 0;
        foreach (var raw in (draft.Technologies ?? Array.Empty<string>()).Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var technology = known.FirstOrDefault(t => string.Equals(t.Name, raw, StringComparison.OrdinalIgnoreCase));
            if (technology is null)
            {
                var made = Technology.Create(raw, Cv.ConfirmCvImportHandler.SlugFor(raw, known), TechCategory.Language);
                if (made.IsFailure) return Result<RepositoryImportResultDto>.Fail(made.Error);
                technology = made.Value;
                _technologies.Add(technology);
                known.Add(technology);
                created++;
            }
            ids.Add(technology.Id.Value);
        }
        if (created > 0) await _uow.SaveChangesAsync(ct);

        var id = await _create.Handle(new CreateWorkItemCommand(
            command.ActorId, command.PortfolioId, draft.Title, draft.Summary, draft.Slug,
            draft.Start, null, command.DisciplineIds ?? Array.Empty<Guid>()), ct);
        if (id.IsFailure) return Result<RepositoryImportResultDto>.Fail(id.Error);

        var facet = await _facet.Handle(new SetWorkItemFacetCommand(command.ActorId, id.Value,
            new FacetDto("Code", Code: new CodeFacetDto(ids, draft.RepositoryUrl, draft.LiveUrl))), ct);
        if (facet.IsFailure) return Result<RepositoryImportResultDto>.Fail(facet.Error);

        var blocks = 0;
        if (draft.Body is { Length: > 0 })
        {
            var written = await _blocks.Handle(new ReplaceWorkItemBlocksCommand(command.ActorId, id.Value,
                new[] { new BlockDto("RichText", Markdown: draft.Body) }), ct);
            if (written.IsFailure) return Result<RepositoryImportResultDto>.Fail(written.Error);
            blocks = written.Value;
        }

        return Result<RepositoryImportResultDto>.Ok(new RepositoryImportResultDto(id.Value, draft.Slug, ids.Count, created, blocks));
    }
}
