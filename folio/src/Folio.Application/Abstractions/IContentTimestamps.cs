using Folio.Domain.Common;

namespace Folio.Application.Abstractions;

/// <summary>When a portfolio and each of its work items were last actually changed.</summary>
public sealed record LastModified(
    DateTimeOffset Portfolio, IReadOnlyDictionary<WorkItemId, DateTimeOffset> Items);

/// <summary>
/// Reads the timestamps the domain deliberately does not carry.
///
/// <para><c>CreatedAtUtc</c> and <c>UpdatedAtUtc</c> are shadow properties, added centrally in
/// <c>OnModelCreating</c> so a new aggregate cannot be introduced without them. That is the right
/// place for them - they are a persistence fact, not a domain one - and it means nothing above
/// infrastructure can read them.</para>
///
/// <para>Which left the sitemap emitting <c>PublishedAt</c> as its <c>lastmod</c>. SCHEMA warned
/// about exactly this: a page edited after publication keeps its original date, so a crawler is
/// told nothing changed and the edit waits for a recrawl that has no reason to come. The fields
/// were added and the sitemap was never rewired to them.</para>
///
/// <para>A port rather than a repository method, because this is the one question that needs the
/// shadow columns and nothing else does. A wider seam would invite the domain to start carrying
/// timestamps it was deliberately relieved of.</para>
/// </summary>
public interface IContentTimestamps
{
    Task<LastModified> ForPortfolio(PortfolioId portfolioId, CancellationToken ct);
}
