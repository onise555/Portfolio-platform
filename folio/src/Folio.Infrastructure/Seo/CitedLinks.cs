using Folio.Domain.Portfolios;
using Folio.Domain.Work;
using Folio.Domain.Work.Facets;

namespace Folio.Infrastructure.Seo;

/// <summary>Every outward address a portfolio puts in front of a reader, and where it sits.</summary>
public sealed record CitedLink(string Url, string Where);

/// <summary>
/// Collects the links a portfolio points at.
///
/// <para>Written as one list rather than discovered per caller, because the failure mode of this
/// feature is silence: a site that is missed is a link nobody ever checks, and nothing anywhere
/// says so. Fourteen places in this domain hold a <c>WebUrl</c>, and the guardrail beside this
/// counts them against what is gathered here - so adding a fifteenth without adding it here is a
/// failing test rather than a quiet gap.</para>
///
/// <para>Only published work is walked. A draft's links are the owner's problem while they are
/// still writing it, and telling somebody that the repository behind an unpublished piece is
/// private is telling them something they already know.</para>
/// </summary>
public static class CitedLinks
{
    public static IReadOnlyList<CitedLink> Of(Portfolio portfolio, IEnumerable<WorkItem> published)
    {
        var links = new List<CitedLink>();

        void Add(string? url, string where)
        {
            if (!string.IsNullOrWhiteSpace(url)) links.Add(new CitedLink(url, where));
        }

        // ---- the person ----
        Add(portfolio.Contact.BookingUrl?.Value, "the booking link");

        foreach (var social in portfolio.Contact.Links)
            Add(social.Url.Value, $"the {social.Kind} link");

        foreach (var job in portfolio.Experience)
            Add(job.CompanyUrl?.Value, $"the company link for {job.Company}");

        foreach (var certificate in portfolio.Certificates)
            Add(certificate.CredentialUrl?.Value, $"the credential for \"{certificate.Title}\"");

        // ---- the work ----
        foreach (var item in published)
        {
            // An award belongs to the piece that won it, not to the person.
            foreach (var award in item.Awards)
                Add(award.Url?.Value, $"the award link on \"{item.Title}\"");

            if (item.Facet<CodeFacet>() is { } code)
            {
                Add(code.Repository?.Value, $"the repository for \"{item.Title}\"");
                Add(code.Live?.Value, $"the live link for \"{item.Title}\"");
                Add(code.Package?.Value, $"the package link for \"{item.Title}\"");
            }

            if (item.Facet<GameFacet>() is { } game)
            {
                Add(game.PlayableUrl?.Value, $"the playable build of \"{item.Title}\"");

                foreach (var store in game.Stores)
                    Add(store.Url.Value, $"the {store.Store} page for \"{item.Title}\"");
            }

            if (item.Facet<FilmFacet>() is { } film)
                Add(film.ExternalUrl?.Value, $"the external link for \"{item.Title}\"");

            foreach (var block in item.Blocks.OfType<EmbedBlock>())
                Add(block.Url.Value, $"an embed in \"{item.Title}\"");
        }

        // The same address can be cited twice - a repository linked from the facet and embedded in
        // a block. One check, and the first place it was found is the one worth naming.
        return links
            .GroupBy(l => l.Url, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
    }
}
