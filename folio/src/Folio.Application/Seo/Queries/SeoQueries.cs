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
    private readonly IPortfolioRepository _portfolios;
    private readonly IWorkItemRepository _work;
    private readonly IContentTimestamps _timestamps;

    public GetSiteMapHandler(
        IPortfolioRepository portfolios, IWorkItemRepository work, IContentTimestamps timestamps)
    {
        _portfolios = portfolios;
        _work = work;
        _timestamps = timestamps;
    }

    public async Task<Result<SiteMapDto>> Handle(GetSiteMapQuery q, CancellationToken ct)
    {
        var portfolio = await _portfolios.GetBySlug(q.PortfolioSlug, ct);
        if (portfolio is null || portfolio.State != PublicationState.Published)
            return Result<SiteMapDto>.Fail(ApplicationErrors.PortfolioNotFound);

        var items = await _work.ListAll(portfolio.Id, publishedOnly: true, ct);

        // lastmod is when the page last changed, not when it first went up. SCHEMA warned about
        // this exactly: a case study edited after publication kept its original date, so a crawler
        // was told nothing had changed and the edit waited for a recrawl with no reason to come.
        // PublishedAt is the floor, because an item edited only before it went live should not
        // advertise a date earlier than its own publication.
        var changed = await _timestamps.ForPortfolio(portfolio.Id, ct);

        DateTimeOffset Modified(WorkItem w) =>
            changed.Items.TryGetValue(w.Id, out var at) && at > w.PublishedAt
                ? at
                : w.PublishedAt ?? changed.Portfolio;

        var entries = new List<SiteMapEntryDto>
        {
            new($"/p/{portfolio.Slug.Value}",
                changed.Portfolio > portfolio.PublishedAt ? changed.Portfolio : portfolio.PublishedAt,
                "weekly", "1.0")
        };

        entries.AddRange(items.Select(w =>
            new SiteMapEntryDto($"/p/{portfolio.Slug.Value}/{w.Slug.Value}", Modified(w), "monthly", "0.8",
                // The primary language plus whatever this item was translated into. Listed only
                // when there is more than one, because an hreflang set of one says nothing.
                w.Translations.Count == 0
                    ? null
                    : new[] { w.PrimaryLanguage }.Concat(w.Translations.Select(t => t.Language)).ToList(),
                w.PrimaryLanguage)));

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
                sb.AppendLine($"- [{item.Title}](/p/{portfolio.Slug.Value}/{item.Slug.Value}): {item.Summary}");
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
