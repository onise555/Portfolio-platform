using System.Text;
using Folio.Application.Abstractions;
using Folio.Application.Common;
using Folio.Application.Contracts;
using Folio.Domain.Common;
using Folio.Domain.Work;

namespace Folio.Application.Seo;

public sealed record GetSiteMapQuery(string PortfolioSlug) : IQuery<SiteMapDto>;

public sealed class GetSiteMapHandler : IQueryHandler<GetSiteMapQuery, SiteMapDto>
{
    private readonly ISiteMapSource _source;

    public GetSiteMapHandler(ISiteMapSource source) => _source = source;

    public async Task<Result<SiteMapDto>> Handle(GetSiteMapQuery q, CancellationToken ct)
    {
        var page = await _source.ForSlug(q.PortfolioSlug, ct);
        if (page is null) return Result<SiteMapDto>.Fail(ApplicationErrors.PortfolioNotFound);

        // lastmod is when the page last changed, not when it first went up. SCHEMA warned about
        // this exactly: a case study edited after publication kept its original date, so a crawler
        // was told nothing had changed and the edit waited for a recrawl with no reason to come.
        // PublishedAt is the floor, because an item edited only before it went live should not
        // advertise a date earlier than its own publication.
        static DateTimeOffset Modified(DateTimeOffset updated, DateTimeOffset? published, DateTimeOffset floor) =>
            updated > published ? updated : published ?? floor;

        var home = Modified(page.UpdatedAt, page.PublishedAt, page.UpdatedAt);

        // Every page the site serves, by the site's own addresses (PublicPaths): Home and the
        // fixed pages change when the portfolio does; a piece, an owner page and a throughline
        // each when it does.
        var entries = new List<SiteMapEntryDto>
        {
            new(PublicPaths.Home, home, "weekly", "1.0"),
            new(PublicPaths.WorkIndex, home, "weekly", "0.9"),
            new(PublicPaths.About, home, "monthly", "0.7"),
            new(PublicPaths.Cv, home, "monthly", "0.6"),
            new(PublicPaths.Contact, home, "yearly", "0.5"),
        };

        entries.AddRange(page.Items.Select(w =>
            new SiteMapEntryDto(PublicPaths.Work(w.Slug),
                Modified(w.UpdatedAt, w.PublishedAt, page.UpdatedAt), "monthly", "0.8",
                // The primary language plus whatever this item was translated into. Listed only
                // when there is more than one, because an hreflang set of one says nothing.
                w.Translations.Count == 0
                    ? null
                    : new[] { w.PrimaryLanguage }.Concat(w.Translations).ToList(),
                w.PrimaryLanguage)));

        var threads = page.Threads ?? [];
        if (threads.Count > 0)
        {
            entries.Add(new SiteMapEntryDto(PublicPaths.Threads, threads.Max(t => t.UpdatedAt), "monthly", "0.6"));
            entries.AddRange(threads.Select(t => new SiteMapEntryDto(PublicPaths.Thread(t.Slug), t.UpdatedAt, "monthly", "0.6")));
        }

        entries.AddRange((page.Pages ?? []).Select(p => new SiteMapEntryDto(PublicPaths.Page(p.Slug), p.UpdatedAt, "monthly", "0.5")));

        return Result<SiteMapDto>.Ok(new SiteMapDto(entries));
    }
}

public sealed record GetLlmsTxtQuery(string PortfolioSlug) : IQuery<LlmsTxtDto>;

public sealed class GetLlmsTxtHandler : IQueryHandler<GetLlmsTxtQuery, LlmsTxtDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly ITechnologyRepository _technologies;

    public GetLlmsTxtHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work, ITechnologyRepository technologies)
    {
        _portfolios = portfolios;
        _work = work;
        _technologies = technologies;
    }

    public async Task<Result<LlmsTxtDto>> Handle(GetLlmsTxtQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<LlmsTxtDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var items = await _work.ListAll(portfolio.Id, publishedOnly: true, ct);
        var names = await TechnologyNames.For(_technologies, portfolio, ct);

        var sb = new StringBuilder();
        sb.AppendLine($"# {portfolio.Profile.FullName}");
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(portfolio.Profile.Headline)) sb.AppendLine($"> {portfolio.Profile.Headline}");
        if (!string.IsNullOrWhiteSpace(portfolio.Profile.Location)) sb.AppendLine($"Location: {portfolio.Profile.Location}");
        sb.AppendLine($"Availability: {portfolio.Profile.Availability}");
        sb.AppendLine($"Contact: {portfolio.Contact.Email.Value}");
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(portfolio.Profile.Bio))
        {
            sb.AppendLine("## About");
            sb.AppendLine(portfolio.Profile.Bio);
            sb.AppendLine();
        }

        if (portfolio.Skills.Count > 0)
        {
            sb.AppendLine("## Skills");
            foreach (var skill in portfolio.Skills)
            {
                var name = names.TryGetValue(skill.Technology.Value, out var n) ? n : skill.Technology.ToString();
                var level = skill.Level is null ? string.Empty : $" — {skill.Level}";
                sb.AppendLine($"- {name}{level}{(skill.Note is null ? "" : $" ({skill.Note})")}");
            }
            sb.AppendLine();
        }

        if (items.Count > 0)
        {
            sb.AppendLine("## Work");
            foreach (var item in items)
                sb.AppendLine($"- [{item.Title}]({PublicPaths.Work(item.Slug.Value)}): {item.Summary}");
            sb.AppendLine();
        }

        if (portfolio.Experience.Count > 0)
        {
            sb.AppendLine("## Experience");
            foreach (var e in portfolio.Experience)
            {
                var until = e.Period.End?.ToString("yyyy-MM") ?? "present";
                sb.AppendLine($"- {e.Role}, {e.Company} ({e.Period.Start:yyyy-MM} — {until}, {e.Type})");
            }
            sb.AppendLine();
        }

        if (portfolio.Education.Count > 0)
        {
            sb.AppendLine("## Education");
            foreach (var e in portfolio.Education)
                sb.AppendLine($"- {e.Program}, {e.Institution}");
            sb.AppendLine();
        }

        if (portfolio.Languages.Count > 0)
            sb.AppendLine($"## Languages\n{string.Join(", ", portfolio.Languages.Select(l => $"{l.Name} ({l.Proficiency})"))}");

        return Result<LlmsTxtDto>.Ok(new LlmsTxtDto(sb.ToString()));
    }
}

/// <summary>
/// SPEC 22's second file. <c>llms.txt</c> is the digest - a page of links an agent can follow;
/// this is the corpus - every published piece with its blocks written out as Markdown, the pages
/// and the threads, so an agent that reads one document has read the site. Headings carry
/// stable anchors (<c>{#work-slug}</c>) so a quotation can point at the piece it came from.
/// </summary>
public sealed record GetLlmsFullTxtQuery(string PortfolioSlug) : IQuery<LlmsTxtDto>;

public sealed class GetLlmsFullTxtHandler : IQueryHandler<GetLlmsFullTxtQuery, LlmsTxtDto>
{
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly ITechnologyRepository _technologies;
    private readonly IPageRepository _pages;
    private readonly IThreadRepository _threads;

    public GetLlmsFullTxtHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work, ITechnologyRepository technologies,
        IPageRepository pages, IThreadRepository threads)
    {
        _portfolios = portfolios;
        _work = work;
        _technologies = technologies;
        _pages = pages;
        _threads = threads;
    }

    public async Task<Result<LlmsTxtDto>> Handle(GetLlmsFullTxtQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<LlmsTxtDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var items = await _work.ListAll(portfolio.Id, publishedOnly: true, ct);
        var names = await TechnologyNames.For(_technologies, portfolio, ct);
        var pages = await _pages.ListByPortfolio(portfolio.Id, publishedOnly: true, ct);
        var threads = await _threads.ListByPortfolio(portfolio.Id, ct);

        var published = items.ToDictionary(i => i.Id);

        var sb = new StringBuilder();
        sb.AppendLine($"# {portfolio.Profile.FullName}");
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(portfolio.Profile.Headline)) sb.AppendLine($"> {portfolio.Profile.Headline}");
        if (!string.IsNullOrWhiteSpace(portfolio.Profile.Location)) sb.AppendLine($"Location: {portfolio.Profile.Location}");
        sb.AppendLine($"Availability: {portfolio.Profile.Availability}");
        sb.AppendLine($"Contact: {portfolio.Contact.Email.Value}");
        sb.AppendLine($"Site: {PublicPaths.Home}");
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(portfolio.Profile.Bio))
        {
            sb.AppendLine("## About {#about}");
            sb.AppendLine();
            sb.AppendLine(portfolio.Profile.Bio);
            sb.AppendLine();
        }

        if (portfolio.Skills.Count > 0)
        {
            sb.AppendLine("## Skills {#skills}");
            sb.AppendLine();
            foreach (var skill in portfolio.Skills)
            {
                var name = names.TryGetValue(skill.Technology.Value, out var n) ? n : skill.Technology.ToString();
                var level = skill.Level is null ? string.Empty : $" — {skill.Level}";
                sb.AppendLine($"- {name}{level}{(skill.Note is null ? "" : $" ({skill.Note})")}");
            }
            sb.AppendLine();
        }

        if (items.Count > 0)
        {
            sb.AppendLine("## Work {#work}");
            sb.AppendLine();

            foreach (var item in items)
            {
                sb.AppendLine($"### {item.Title} {{#work-{item.Slug.Value}}}");
                sb.AppendLine();
                sb.AppendLine($"Link: {PublicPaths.Work(item.Slug.Value)}");
                if (item.PublishedAt is { } at) sb.AppendLine($"Published: {at:yyyy-MM-dd}");
                sb.AppendLine($"Period: {item.Period.Start:yyyy-MM} — {item.Period.End?.ToString("yyyy-MM") ?? "present"}");
                sb.AppendLine();
                sb.AppendLine(item.Summary);
                sb.AppendLine();

                foreach (var block in item.Blocks.OrderBy(b => b.Order))
                    BlockMarkdown.Write(sb, block);
            }
        }

        if (pages.Count > 0)
        {
            sb.AppendLine("## Pages {#pages}");
            sb.AppendLine();

            foreach (var page in pages.OrderBy(p => p.Order))
            {
                sb.AppendLine($"### {page.Title} {{#page-{page.Slug.Value}}}");
                sb.AppendLine();
                sb.AppendLine($"Link: {PublicPaths.Page(page.Slug.Value)}");
                sb.AppendLine();

                foreach (var block in page.Blocks.OrderBy(b => b.Order))
                    BlockMarkdown.Write(sb, block);
            }
        }

        // A thread's evidence can point at an item that has since been withdrawn; only what the
        // public can still read is cited, and a thread with nothing left to cite is left out.
        var citable = threads
            .Select(t => (Thread: t, Evidence: t.Evidence.Where(e => published.ContainsKey(e.Work)).ToList()))
            .Where(t => t.Evidence.Count > 0)
            .OrderBy(t => t.Thread.Order)
            .ToList();

        if (citable.Count > 0)
        {
            sb.AppendLine("## Threads {#threads}");
            sb.AppendLine();

            foreach (var (thread, evidence) in citable)
            {
                sb.AppendLine($"### {thread.Title} {{#thread-{thread.Slug.Value}}}");
                sb.AppendLine();
                sb.AppendLine(thread.Claim);
                sb.AppendLine();

                foreach (var e in evidence)
                {
                    var work = published[e.Work];
                    sb.AppendLine($"- [{work.Title}](#work-{work.Slug.Value}): {e.Note}");
                }

                sb.AppendLine();
            }
        }

        if (portfolio.Experience.Count > 0)
        {
            sb.AppendLine("## Experience {#experience}");
            sb.AppendLine();
            foreach (var e in portfolio.Experience)
            {
                var until = e.Period.End?.ToString("yyyy-MM") ?? "present";
                sb.AppendLine($"- {e.Role}, {e.Company} ({e.Period.Start:yyyy-MM} — {until}, {e.Type})");
            }
            sb.AppendLine();
        }

        if (portfolio.Education.Count > 0)
        {
            sb.AppendLine("## Education {#education}");
            sb.AppendLine();
            foreach (var e in portfolio.Education)
                sb.AppendLine($"- {e.Program}, {e.Institution}");
            sb.AppendLine();
        }

        if (portfolio.Languages.Count > 0)
        {
            sb.AppendLine("## Languages {#languages}");
            sb.AppendLine();
            sb.AppendLine(string.Join(", ", portfolio.Languages.Select(l => $"{l.Name} ({l.Proficiency})")));
        }

        return Result<LlmsTxtDto>.Ok(new LlmsTxtDto(sb.ToString()));
    }
}

/// <summary>
/// Each of the eight block kinds as the Markdown an agent can quote. Media is named by its
/// caption rather than resolved: a picture is not text, and resolving it would cost a query per
/// piece for a reader that cannot look at it anyway.
/// </summary>
internal static class BlockMarkdown
{
    public static void Write(StringBuilder sb, Folio.Domain.Work.ContentBlock block)
    {
        switch (block)
        {
            case Folio.Domain.Work.RichTextBlock text:
                sb.AppendLine(text.Body.Value.Trim());
                break;

            case Folio.Domain.Work.CodeBlock code:
                sb.AppendLine($"```{code.Language}");
                sb.AppendLine(code.Code.TrimEnd());
                sb.AppendLine("```");
                break;

            case Folio.Domain.Work.MediaBlock media:
                sb.AppendLine($"*Image: {media.Caption ?? "untitled"}*");
                break;

            case Folio.Domain.Work.DiagramBlock diagram:
                sb.AppendLine("```diagram");
                sb.AppendLine(diagram.Source.TrimEnd());
                sb.AppendLine("```");
                foreach (var (step, i) in diagram.Steps.Select((s, i) => (s, i)))
                    sb.AppendLine($"{i + 1}. {step}");
                break;

            case Folio.Domain.Work.ComparisonBlock comparison:
                sb.AppendLine($"*Before and after, shown as {comparison.Mode}.*");
                break;

            case Folio.Domain.Work.DecisionBlock decision:
                sb.AppendLine($"**Decision: {decision.Title}**");
                sb.AppendLine();
                sb.AppendLine($"Context: {decision.Context}");
                sb.AppendLine();
                sb.AppendLine($"Choice: {decision.Choice}");
                sb.AppendLine();
                sb.AppendLine($"Cost: {decision.Tradeoff}");
                break;

            case Folio.Domain.Work.MetricsBlock metrics:
                sb.AppendLine("| Metric | Value |");
                sb.AppendLine("|---|---|");
                foreach (var m in metrics.Metrics)
                    sb.AppendLine($"| {m.Label} | {m.Value}{(m.Unit is null ? "" : $" {m.Unit}")} |");
                break;

            case Folio.Domain.Work.EmbedBlock embed:
                sb.AppendLine($"[{embed.Provider} embed]({embed.Url.Value})");
                break;
        }

        sb.AppendLine();
    }
}
